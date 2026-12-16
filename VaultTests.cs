using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;

partial class Guard {
    internal static void VerifyVault(string root) {
        static void Check(bool ok){if(!ok)throw new Exception("Testfehler · Guard Tresor");}
        static void Reject(Action action) {
            try {action();}
            catch(Exception e) when(e is IOException or CryptographicException or InvalidDataException or OperationCanceledException or ArgumentException){return;}
            throw new Exception("Unerwarteter Erfolg · Guard Tresor");
        }
        string temp=Directory.CreateDirectory(Path.Combine(root,"vault-test-"+Guid.NewGuid().ToString("N"))).FullName;
        string folder=Path.Combine(temp,"encrypted");
        string index=VaultStore.IndexFile(folder);
        string source=Path.Combine(temp,"test-doc.dat"),target=Path.Combine(temp,"new.dat");
        var data=RandomNumberGenerator.GetBytes(2*1024*1024+313);
        File.WriteAllBytes(source,data);
        string master=VaultGenerate(32,true),secret=VaultGenerate(24,true);
        Check(secret.Length==24&&VaultStrength(secret)==2&&VaultStrength("aaaa")==0);
        Check(VaultGenerate(16,false).All(char.IsLetterOrDigit));
        var entry=new VaultLogin(Guid.NewGuid(),"App","demo@example.invalid",secret,"","Ä");
        var reused=entry with {Id=Guid.NewGuid()};
        Check(!VaultReused([entry],entry.Id,secret)&&VaultReused([entry,reused],entry.Id,secret));
        VaultDocument document;
        using(var v=VaultStore.Open(folder,master,true)) {
            v.SaveAccount(entry);
            var first=File.ReadAllBytes(index);
            v.SaveAccount(entry);
            var second=File.ReadAllBytes(index);
            Check(!first.AsSpan(40,12).SequenceEqual(second.AsSpan(40,12)));
            Check(second.AsSpan().IndexOf(Encoding.UTF8.GetBytes(entry.Login))<0&&
                second.AsSpan().IndexOf(Encoding.UTF8.GetBytes(secret))<0);
            document=v.Import(source,default);
            Check(File.ReadAllBytes(source).SequenceEqual(data));
            Check(File.ReadAllBytes(v.Blob(document.Id)).AsSpan().IndexOf(data.AsSpan(0,128))<0);
            Check(File.ReadAllBytes(index).AsSpan().IndexOf("test-doc.dat"u8)<0);
            Reject(()=>v.Import(index,default));
            Reject(()=>v.Import(source,new CancellationToken(true)));
            Check(v.Index.Documents.Length==1);
        }
        Reject(()=>VaultStore.Open(folder,master+"!",false).Dispose());
        Reject(()=>VaultStore.Open(folder,master,true).Dispose());
        using(var v=VaultStore.Open(folder,master,false)) {
            Check(v.Index.Accounts.Single()==entry&&v.Index.Documents.Single()==document);
            Reject(()=>v.Export(document,source,default));
            Check(File.ReadAllBytes(source).SequenceEqual(data));
            v.Export(document,target,default);
            Check(File.ReadAllBytes(target).SequenceEqual(data));
            string empty=Path.Combine(temp,"empty"),emptyOut=empty+".copy";
            File.WriteAllBytes(empty,[]);
            var zero=v.Import(empty,default);
            v.Export(zero,emptyOut,default);
            Check(new FileInfo(emptyOut).Length==0);
            v.RemoveDocument(zero.Id);
            Check(File.Exists(empty)&&!File.Exists(v.Blob(zero.Id)));
            var packed=File.ReadAllBytes(v.Blob(document.Id));
            packed[^1]^=1;
            File.WriteAllBytes(v.Blob(document.Id),packed);
            Reject(()=>v.Export(document,target+".bad",default));
            Check(!File.Exists(target+".bad"));
            v.RemoveAccount(entry.Id);
            Check(v.Index.Accounts.Length==0);
        }
        var changed=File.ReadAllBytes(index);
        changed[^1]^=1;
        File.WriteAllBytes(index,changed);
        Reject(()=>VaultStore.Open(folder,master,false).Dispose());
    }
}
