using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;

partial class Guard
{
    // The path is passed by Run in the child process environment, never as script text.
    private const string LocalFileScan = """
        function Assert-DefenderActive {
            $s = Get-MpComputerStatus -ErrorAction Stop
            if (!$s.AMServiceEnabled -or !$s.AntivirusEnabled -or $s.AMRunningMode -ne 'Normal') {
                throw 'Defender unavailable'
            }
        }

        Assert-DefenderActive
        $target = $env:GUARD_TARGET
        $before = Get-Item -LiteralPath $target -Force -ErrorAction Stop
        if ($before -isnot [System.IO.FileInfo]) { throw 'File required' }
        $length = $before.Length
        $written = $before.LastWriteTimeUtc
        $start = [DateTime]::UtcNow.AddSeconds(-1)
        Start-MpScan -ScanType CustomScan -ScanPath $target -ErrorAction Stop | Out-Null
        Assert-DefenderActive

        # A detection can be published shortly after the scan returns.
        Start-Sleep -Milliseconds 1000
        $ids = @{}
        foreach ($d in (Get-MpThreatDetection -ErrorAction Stop)) {
            if (!$d.InitialDetectionTime -or $d.InitialDetectionTime.ToUniversalTime() -lt $start) { continue }
            foreach ($resource in $d.Resources) {
                $item = ([string]$resource) -replace '^(?:containerfile|file):_?', ''
                # Defender may identify an archive member as <outer path>-><member>.
                if ($item.Equals($target, [StringComparison]::OrdinalIgnoreCase) -or
                    $item.StartsWith($target + '->', [StringComparison]::OrdinalIgnoreCase)) {
                    $id = [string]$d.ThreatID
                    $ids[$id] = 'Defender-ID ' + $id
                    break
                }
            }
        }
        if ($ids.Count -gt 0) {
            try {
                foreach ($t in (Get-MpThreat -ErrorAction Stop)) {
                    $id = [string]$t.ThreatID
                    if ($ids.ContainsKey($id) -and ![string]::IsNullOrWhiteSpace($t.ThreatName)) {
                        $ids[$id] = [string]$t.ThreatName
                    }
                }
            } catch {
                # Preserve positive detections even when display names are unavailable.
            }
        } else {
            $after = Get-Item -LiteralPath $target -Force -ErrorAction Stop
            if ($after -isnot [System.IO.FileInfo] -or $after.Length -ne $length -or
                $after.LastWriteTimeUtc -ne $written) { throw 'File changed' }
        }
        ConvertTo-Json -InputObject @($ids.Values) -Compress
        """;

    // An empty array means no matching recent detection, not a guarantee of safety.
    private static async Task<string[]> CheckLocalFileAsync(string path)
    {
        try
        {
            if (!Path.IsPathFullyQualified(path)) throw new ArgumentException();
            var json = await Run(LocalFileScan, Path.GetFullPath(path));
            var names = JsonSerializer.Deserialize<string[]>(json);
            if (names == null || names.Any(string.IsNullOrWhiteSpace)) throw new JsonException();
            return names.Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(n => n).ToArray();
        }
        catch (Exception)
        {
            throw new InvalidOperationException(
                L("Keine verlässliche Dateiprüfung möglich. Prüfe, ob Microsoft Defender aktiv und die Datei verfügbar ist.","The file could not be checked reliably. Make sure Microsoft Defender is active and the file is available.","Impossible de vérifier le fichier de manière fiable. Vérifiez que Microsoft Defender est actif et que le fichier est accessible."));
        }
    }
}
