using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading;

partial class Guard {
    sealed record VaultLogin(Guid Id,string App,string Login,string Secret,string Url,string Notes);
    sealed record VaultDocument(Guid Id,string Name,long Size);
    sealed record VaultIndex(VaultLogin[] Accounts,VaultDocument[] Documents);

    // Independent from Luma. Account fields and original filenames live only in the encrypted index.
    sealed class VaultStore : IDisposable {
        const int SaltSize=32,NonceSize=12,TagSize=16,HeaderSize=8+SaltSize+NonceSize+TagSize;
        const int ChunkSize=1024*1024,IndexLimit=16*1024*1024;
        static ReadOnlySpan<byte> Magic=>"GuardV01"u8;
        readonly string folder;
        readonly byte[] key,salt;
        readonly FileStream lease;
        bool disposed;
        internal VaultIndex Index {get;private set;}=new([],[]);
        internal static string IndexFile(string folder)=>Path.Combine(folder,"index.guard");
        internal string Blob(Guid id)=>Path.Combine(folder,id.ToString("N")+".guard");
        VaultStore(string folder,byte[] key,byte[] salt,FileStream lease) {
            this.folder=folder;this.key=key;this.salt=salt;this.lease=lease;
        }

        internal static VaultStore Open(string folder,string password,bool create) {
            if(password.Length<14||password.Length>1024)throw new ArgumentException();
            if(create)Directory.CreateDirectory(folder);
            var lease=new FileStream(Path.Combine(folder,"session.lock"),FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None);
            byte[] key=null;
            try {
                byte[] encrypted=null,salt;
                if(create) {
                    if(File.Exists(IndexFile(folder))||Directory.EnumerateFiles(folder,"*.guard").Any())
                        throw new IOException();
                    salt=RandomNumberGenerator.GetBytes(SaltSize);
                } else {
                    using var file=File.OpenRead(IndexFile(folder));
                    if(file.Length is <=HeaderSize or >IndexLimit+HeaderSize)throw new InvalidDataException();
                    encrypted=new byte[(int)file.Length];
                    file.ReadExactly(encrypted);
                    if(!encrypted.AsSpan(0,8).SequenceEqual(Magic))throw new InvalidDataException();
                    salt=encrypted.AsSpan(8,SaltSize).ToArray();
                }
                key=Rfc2898DeriveBytes.Pbkdf2(password,salt,600000,HashAlgorithmName.SHA256,32);
                var result=new VaultStore(folder,key,salt,lease);
                if(create)result.Save(result.Index,true);
                else result.Index=result.Unpack(encrypted);
                return result;
            } catch {
                if(key!=null)CryptographicOperations.ZeroMemory(key);
                lease.Dispose();
                throw;
            }
        }

        VaultIndex Unpack(byte[] bytes) {
            var plain=new byte[bytes.Length-HeaderSize];
            try {
                using var aes=new AesGcm(key,TagSize);
                aes.Decrypt(bytes.AsSpan(40,NonceSize),bytes.AsSpan(HeaderSize),bytes.AsSpan(52,TagSize),plain,bytes.AsSpan(0,40));
                var model=JsonSerializer.Deserialize<VaultIndex>(plain);
                if(model?.Accounts==null||model.Documents==null||
                   model.Accounts.Any(a=>a?.App==null||a.Login==null||a.Secret==null||a.Url==null||a.Notes==null)||
                   model.Documents.Any(d=>d?.Name==null||Path.GetFileName(d.Name)!=d.Name||d.Size<0))
                    throw new InvalidDataException();
                return model;
            } finally {CryptographicOperations.ZeroMemory(plain);}
        }

        void Save(VaultIndex next,bool create=false) {
            ObjectDisposedException.ThrowIf(disposed,this);
            byte[] plain=JsonSerializer.SerializeToUtf8Bytes(next);
            try {
                if(plain.Length>IndexLimit)throw new InvalidDataException();
                byte[] encrypted=new byte[plain.Length+HeaderSize];
                Magic.CopyTo(encrypted);
                salt.CopyTo(encrypted,8);
                var nonce=encrypted.AsSpan(40,NonceSize);
                RandomNumberGenerator.Fill(nonce);
                using var aes=new AesGcm(key,TagSize);
                aes.Encrypt(nonce,plain,encrypted.AsSpan(HeaderSize),encrypted.AsSpan(52,TagSize),encrypted.AsSpan(0,40));
                string target=IndexFile(folder);
                string temp=Path.Combine(folder,Guid.NewGuid().ToString("N")+".tmp");
                bool created=false;
                try {
                    using(var file=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None)) {
                        created=true;
                        file.Write(encrypted);file.Flush(true);
                    }
                    if(create)File.Move(temp,target);
                    else File.Replace(temp,target,null);
                    created=false;
                    Index=next;
                } finally {if(created)File.Delete(temp);}
            } finally {CryptographicOperations.ZeroMemory(plain);}
        }

        internal void SaveAccount(VaultLogin entry) {
            if(string.IsNullOrWhiteSpace(entry.App)||string.IsNullOrEmpty(entry.Secret))throw new ArgumentException();
            Save(Index with {Accounts=Index.Accounts.Where(a=>a.Id!=entry.Id).Append(entry).ToArray()});
        }
        internal void RemoveAccount(Guid id)=>Save(Index with {Accounts=Index.Accounts.Where(a=>a.Id!=id).ToArray()});
        internal void RemoveDocument(Guid id) {
            if(!Index.Documents.Any(d=>d.Id==id))return;
            Save(Index with {Documents=Index.Documents.Where(d=>d.Id!=id).ToArray()});
            File.Delete(Blob(id));
        }

        internal void CheckExternal(string path) {
            string root=Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder))+Path.DirectorySeparatorChar;
            if(Path.GetFullPath(path).StartsWith(root,StringComparison.OrdinalIgnoreCase))throw new IOException();
        }

        // Every file ID is random and immutable. A separate key per ID and a counter per chunk
        // bind order and length, including one authenticated empty chunk for a zero-byte file.
        void Transfer(FileStream input,FileStream output,VaultDocument doc,bool encrypt,CancellationToken cancel,Action<long> progress) {
            if(doc.Size<0||doc.Size>(long)uint.MaxValue*ChunkSize)throw new InvalidDataException();
            byte[] plain=new byte[ChunkSize],cipher=new byte[ChunkSize],tag=new byte[TagSize],nonce=new byte[NonceSize];
            Span<byte> aad=stackalloc byte[24];
            doc.Id.TryWriteBytes(aad);
            BinaryPrimitives.WriteInt64BigEndian(aad[16..],doc.Size);
            byte[] subkey=HKDF.DeriveKey(HashAlgorithmName.SHA256,key,32,doc.Id.ToByteArray(),"Guard.v1.file"u8.ToArray());
            try {
                using var aes=new AesGcm(subkey,TagSize);
                if(encrypt) {
                    RandomNumberGenerator.Fill(nonce.AsSpan(0,8));
                    output.Write(nonce,0,8);
                } else input.ReadExactly(nonce,0,8);
                long done=0;
                uint index=0;
                do {
                    cancel.ThrowIfCancellationRequested();
                    BinaryPrimitives.WriteUInt32BigEndian(nonce.AsSpan(8),index++);
                    int count=(int)Math.Min(ChunkSize,doc.Size-done);
                    if(encrypt) {
                        input.ReadExactly(plain,0,count);
                        aes.Encrypt(nonce,plain.AsSpan(0,count),cipher.AsSpan(0,count),tag,aad);
                        output.Write(tag);output.Write(cipher,0,count);
                    } else {
                        input.ReadExactly(tag);input.ReadExactly(cipher,0,count);
                        aes.Decrypt(nonce,cipher.AsSpan(0,count),tag,plain.AsSpan(0,count),aad);
                        output?.Write(plain,0,count);
                    }
                    done+=count;
                    progress?.Invoke(done);
                } while(done<doc.Size);
                if(input.Position!=input.Length)throw new InvalidDataException();
                cancel.ThrowIfCancellationRequested();
            } finally {
                CryptographicOperations.ZeroMemory(plain);
                CryptographicOperations.ZeroMemory(subkey);
            }
        }

        internal VaultDocument Import(string path,CancellationToken cancel,Action<long> progress=null) {
            ObjectDisposedException.ThrowIf(disposed,this);
            CheckExternal(path);
            using var input=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read);
            var doc=new VaultDocument(Guid.NewGuid(),Path.GetFileName(path),input.Length);
            string target=Blob(doc.Id);
            bool created=false;
            try {
                using(var output=new FileStream(target,FileMode.CreateNew,FileAccess.ReadWrite,FileShare.None)) {
                    created=true;
                    Transfer(input,output,doc,true,cancel,progress);
                    output.Flush(true);
                    output.Position=0;
                    Transfer(output,null,doc,false,cancel,null);
                }
                Save(Index with {Documents=Index.Documents.Append(doc).ToArray()});
                created=false;
                return doc;
            } finally {if(created)File.Delete(target);}
        }

        internal void Export(VaultDocument doc,string path,CancellationToken cancel,Action<long> progress=null) {
            ObjectDisposedException.ThrowIf(disposed,this);
            CheckExternal(path);
            using var input=new FileStream(Blob(doc.Id),FileMode.Open,FileAccess.Read,FileShare.Read);
            // Authenticate every chunk on the same handle before creating the requested plaintext export.
            Transfer(input,null,doc,false,cancel,null);
            input.Position=0;
            bool created=false;
            try {
                using(var output=new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.None)) {
                    created=true;
                    Transfer(input,output,doc,false,cancel,progress);
                    output.Flush(true);
                }
                created=false;
            } finally {if(created)File.Delete(path);}
        }

        public void Dispose() {
            if(disposed)return;
            disposed=true;
            Index=new([],[]);
            CryptographicOperations.ZeroMemory(key);
            lease.Dispose();
        }
    }

    static string VaultGenerate(int count,bool symbols) {
        if(count is <12 or >128)throw new ArgumentOutOfRangeException(nameof(count));
        string[] groups=["abcdefghijkmnopqrstuvwxyz","ABCDEFGHJKLMNPQRSTUVWXYZ","23456789","!#$%&*+-=?@_"];
        if(!symbols)groups=groups[..3];
        string alphabet=string.Concat(groups),value;
        do {value=RandomNumberGenerator.GetString(alphabet,count);}
        while(groups.Any(g=>!value.Any(g.Contains)));
        return value;
    }
    static int VaultStrength(string value) {
        if(value.Length<12||value.Distinct().Count()<6)return 0;
        int kinds=new[]{value.Any(char.IsLower),value.Any(char.IsUpper),value.Any(char.IsDigit),
            value.Any(c=>!char.IsLetterOrDigit(c))}.Count(x=>x);
        return (value.Length>=16&&kinds>=3)||(value.Length>=22&&value.Distinct().Count()>=10)?2:1;
    }
    static bool VaultReused(IEnumerable<VaultLogin> accounts,Guid except,string secret)=>
        secret.Length>0&&accounts.Any(a=>a.Id!=except&&a.Secret==secret);
}
