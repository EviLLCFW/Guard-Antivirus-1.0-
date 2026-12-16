#nullable enable
using System;
using System.Buffers;
using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;

internal static class VirusTotalHash
{
    private const int ChunkSize = 1024 * 1024;
    private const int ProgressIntervalMs = 150;

    // Opening the file and hashing cached reads can both be synchronous.
    // Keep them off the WPF dispatcher even when ReadAsync completes immediately.
    internal static Task<string> ComputeAsync(string path, IProgress<(long Done, long Total)>? progress,
        CancellationToken token) => Task.Run(() => ReadAsync(path, progress, token), token);

    private static async Task<string> ReadAsync(string path, IProgress<(long Done, long Total)>? progress,
        CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read,
            bufferSize: 64 * 1024, FileOptions.Asynchronous | FileOptions.SequentialScan);
        long total = file.Length;
        DateTime modified = File.GetLastWriteTimeUtc(file.SafeFileHandle);
        long done = 0;
        using var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        byte[] buffer = ArrayPool<byte>.Shared.Rent(ChunkSize);
        try
        {
            if (total > 0) progress?.Report((0, total));
            var timer = Stopwatch.StartNew();
            while (done < total)
            {
                token.ThrowIfCancellationRequested();
                int wanted = (int)Math.Min(ChunkSize, total - done);
                int n = await file.ReadAsync(buffer.AsMemory(0, wanted), token).ConfigureAwait(false);
                if (n == 0) throw new EndOfStreamException(Guard.L("Die Datei konnte nicht vollständig gelesen werden.","Could not read the entire file.","Impossible de lire le fichier en entier."));
                token.ThrowIfCancellationRequested();
                sha.AppendData(buffer, 0, n);
                done += n;
                if (done < total && timer.ElapsedMilliseconds >= ProgressIntervalMs)
                {
                    progress?.Report((done, total));
                    timer.Restart();
                }
            }
            token.ThrowIfCancellationRequested();
            if (file.Length != total || File.GetLastWriteTimeUtc(file.SafeFileHandle) != modified)
                throw new IOException(Guard.L("Die Datei wurde während der Prüfung verändert. Bitte erneut auswählen.","The file changed during the check. Select it again.","Le fichier a changé pendant le contrôle. Sélectionnez-le à nouveau."));
            string digest = Convert.ToHexStringLower(sha.GetHashAndReset());
            progress?.Report((done, total));
            token.ThrowIfCancellationRequested();
            return digest;
        }
        finally { ArrayPool<byte>.Shared.Return(buffer, clearArray: true); }
    }

    // Synchronous progress delivery for deterministic tests, independent of the UI context.
    private sealed class TestProgress(Action<(long Done, long Total)> report) : IProgress<(long Done, long Total)>
    {
        public void Report((long Done, long Total) value) => report(value);
    }

    internal static void SelfTest(string tempDirectory)
    {
        string path = Path.Combine(tempDirectory, "test-sha-" + Guid.NewGuid().ToString("N") + ".bin");
        bool created = false;
        try
        {
            using (var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                created = true;
                file.Write("abc"u8);
            }
            var digest = ComputeAsync(path, null, CancellationToken.None).GetAwaiter().GetResult();
            if (digest != "ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad")
                throw new Exception("Testfehler: SHA-256 für abc");
            using var cancel = new CancellationTokenSource();
            var progress = new TestProgress(_ => cancel.Cancel());
            try
            {
                ComputeAsync(path, progress, cancel.Token).GetAwaiter().GetResult();
                throw new Exception("Testfehler: SHA-256-Abbruch");
            }
            catch (OperationCanceledException) when (cancel.IsCancellationRequested) { }
        }
        finally { if (created) File.Delete(path); }
    }

    internal static void LargeTest(string tempDirectory)
    {
        const long size = 700L * 1024 * 1024;
        string path = Path.Combine(tempDirectory, "test-sha-large-" + Guid.NewGuid().ToString("N") + ".bin");
        bool created = false;
        try
        {
            using (var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                created = true;
                file.SetLength(size);
                file.Position = size - 1;
                file.WriteByte(0xA7);
            }
            long last = -1;
            var progress = new TestProgress(p =>
            {
                if (p.Total != size || p.Done < last || p.Done > size)
                    throw new Exception("Testfehler: SHA-256-Fortschritt");
                last = p.Done;
            });
            string digest = ComputeAsync(path, progress, CancellationToken.None).GetAwaiter().GetResult();
            using var original = File.OpenRead(path);
            if (last != size || digest != Convert.ToHexStringLower(SHA256.HashData(original)))
                throw new Exception("Testfehler: SHA-256 für 700 MiB");
        }
        finally { if (created) File.Delete(path); }
    }
}
