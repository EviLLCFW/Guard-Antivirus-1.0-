using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;

internal static class VirusTotalKey
{
    // Domain separation, not a second secret. DPAPI binds the data to this Windows user.
    private static readonly byte[] Purpose = Encoding.UTF8.GetBytes("Guard.VirusTotal.ApiKey.v1");
    private const DataProtectionScope Scope = DataProtectionScope.CurrentUser;

    private static string KeyPath
    {
        get
        {
            var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            if (!Path.IsPathFullyQualified(local))
                throw new InvalidOperationException(Guard.L("Das lokale Windows-Profil ist nicht verfügbar.","Local Windows profile unavailable.","Profil Windows local indisponible."));
            return Path.Combine(local, "Guard", "VirusTotal.dpapi");
        }
    }

    internal static bool Exists => File.Exists(KeyPath);
    internal static string Load() => ReadKey(KeyPath);
    internal static void Save(string key) => WriteKey(KeyPath, key);
    internal static void Delete() => RemoveKey(KeyPath);

    private static bool Valid(string key)
    {
        if (key.Length is 0 or > 512) return false;
        foreach (char c in key)
            if (c < '!' || c > '~') return false;
        return true;
    }

    private static string ReadKey(string path)
    {
        try
        {
            using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
            if (file.Length is <= 0 or > 65536) throw new CryptographicException();
            var encrypted = new byte[(int)file.Length];
            file.ReadExactly(encrypted);
            var plain = ProtectedData.Unprotect(encrypted, Purpose, Scope);
            try
            {
                string key = Encoding.UTF8.GetString(plain);
                if (!Valid(key)) throw new CryptographicException();
                return key;
            }
            finally { CryptographicOperations.ZeroMemory(plain); }
        }
        catch (FileNotFoundException) { return ""; }
        catch (DirectoryNotFoundException) { return ""; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or CryptographicException)
        {
            throw new InvalidOperationException(Guard.L("Der gespeicherte VirusTotal-Schlüssel ist nicht lesbar. Bitte erneut eingeben.","Cannot read the saved VirusTotal key. Enter it again.","Clé VirusTotal enregistrée illisible. Saisissez-la de nouveau."));
        }
    }

    private static void WriteKey(string path, string key)
    {
        key = key?.Trim() ?? "";
        if (!Valid(key))
            throw new InvalidOperationException(Guard.L("Bitte einen gültigen VirusTotal-API-Schlüssel ohne Leerzeichen eingeben.","Enter a valid VirusTotal API key without spaces.","Saisissez une clé API VirusTotal valide sans espaces."));

        var plain = Encoding.UTF8.GetBytes(key);
        string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        bool created = false;
        try
        {
            byte[] encrypted = ProtectedData.Protect(plain, Purpose, Scope);
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                created = true;
                stream.Write(encrypted);
                stream.Flush(true);
            }
            File.Move(temp, path, overwrite: true);
            created = false;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or CryptographicException)
        {
            throw new InvalidOperationException(Guard.L("Der VirusTotal-Schlüssel konnte nicht verschlüsselt gespeichert werden.","Could not save an encrypted copy of the VirusTotal key.","Impossible de chiffrer et d’enregistrer la clé VirusTotal."));
        }
        finally
        {
            CryptographicOperations.ZeroMemory(plain);
            if (created)
            {
                try { File.Delete(temp); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
            }
        }
    }

    private static void RemoveKey(string path)
    {
        try { File.Delete(path); }
        catch (DirectoryNotFoundException) { }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new InvalidOperationException(Guard.L("Der VirusTotal-Schlüssel konnte nicht entfernt werden.","Could not remove the VirusTotal key.","Impossible de supprimer la clé VirusTotal."));
        }
    }

    internal static void SelfTest(string tempDirectory)
    {
        string path = Path.Combine(tempDirectory, "test-" + Guid.NewGuid().ToString("N") + ".dpapi");
        string dummy = Guid.NewGuid().ToString("N");
        try
        {
            if (ReadKey(path) != "") throw new Exception("Testfehler: leerer Schlüsselspeicher");
            WriteKey(path, dummy);
            if (ReadKey(path) != dummy || File.ReadAllBytes(path).AsSpan().IndexOf(Encoding.UTF8.GetBytes(dummy)) >= 0)
                throw new Exception("Testfehler: verschlüsselter Schlüsselspeicher");
            WriteKey(path, dummy + "2");
            if (ReadKey(path) != dummy + "2") throw new Exception("Testfehler: Schlüsselwechsel");
            File.WriteAllBytes(path, new byte[] { 1, 2, 3 });
            try { ReadKey(path); throw new Exception("Testfehler: defekter Schlüssel akzeptiert"); }
            catch (InvalidOperationException) { }
        }
        finally { RemoveKey(path); }
        if (File.Exists(path) || ReadKey(path) != "") throw new Exception("Testfehler: Schlüssel entfernen");
    }
}
