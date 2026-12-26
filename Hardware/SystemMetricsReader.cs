using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;

namespace Aeroflow.Hardware;

public sealed class SystemMetricsReader
{
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
    private struct MEMORYSTATUSEX
    {
        public uint dwLength;
        public uint dwMemoryLoad;
        public ulong ullTotalPhys;
        public ulong ullAvailPhys;
        public ulong ullTotalPageFile;
        public ulong ullAvailPageFile;
        public ulong ullTotalVirtual;
        public ulong ullAvailVirtual;
        public ulong ullAvailExtendedVirtual;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct FILETIME
    {
        public uint dwLowDateTime;
        public uint dwHighDateTime;
        public readonly ulong ToUInt64() => ((ulong)dwHighDateTime << 32) | dwLowDateTime;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Auto, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GlobalMemoryStatusEx(ref MEMORYSTATUSEX lpBuffer);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetSystemTimes(out FILETIME idleTime, out FILETIME kernelTime, out FILETIME userTime);

    private ulong _prevIdle;
    private ulong _prevKernel;
    private ulong _prevUser;
    private bool _hasCpuSample;
    private DateTime _lastNvidiaQueryUtc = DateTime.MinValue;
    private NvidiaMetrics _cachedNvidia = new();

    public readonly record struct RamMetrics(double UsedGb, double TotalGb, double Percent);

    public readonly record struct NvidiaMetrics(
        int? TempC = null,
        double? LoadPct = null,
        double? PowerW = null,
        double? VramUsedGb = null,
        double? VramTotalGb = null
    );

    public RamMetrics ReadRam()
    {
        var mem = new MEMORYSTATUSEX { dwLength = (uint)Marshal.SizeOf<MEMORYSTATUSEX>() };
        if (!GlobalMemoryStatusEx(ref mem) || mem.ullTotalPhys == 0)
            return new RamMetrics(0, 0, 0);

        double totalGb = mem.ullTotalPhys / (1024.0 * 1024.0 * 1024.0);
        double availGb = mem.ullAvailPhys / (1024.0 * 1024.0 * 1024.0);
        double usedGb = Math.Max(0, totalGb - availGb);
        double pct = Math.Clamp((usedGb / totalGb) * 100.0, 0, 100);
        return new RamMetrics(Math.Round(usedGb, 1), Math.Round(totalGb, 1), Math.Round(pct, 1));
    }

    public double ReadCpuLoad()
    {
        if (!GetSystemTimes(out var idleFt, out var kernelFt, out var userFt))
            return 0;

        ulong idle = idleFt.ToUInt64();
        ulong kernel = kernelFt.ToUInt64();
        ulong user = userFt.ToUInt64();

        if (!_hasCpuSample)
        {
            _prevIdle = idle;
            _prevKernel = kernel;
            _prevUser = user;
            _hasCpuSample = true;
            return 0;
        }

        ulong idleDelta = idle - _prevIdle;
        ulong kernelDelta = kernel - _prevKernel;
        ulong userDelta = user - _prevUser;
        _prevIdle = idle;
        _prevKernel = kernel;
        _prevUser = user;

        ulong total = kernelDelta + userDelta;
        if (total == 0) return 0;
        double busy = (double)(total - idleDelta) / total * 100.0;
        return Math.Round(Math.Clamp(busy, 0, 100), 1);
    }

    public NvidiaMetrics ReadNvidia(bool force = false)
    {
        if (!force && (DateTime.UtcNow - _lastNvidiaQueryUtc).TotalMilliseconds < 1400)
            return _cachedNvidia;

        _lastNvidiaQueryUtc = DateTime.UtcNow;

        try
        {
            using var proc = new Process();
            proc.StartInfo = new ProcessStartInfo
            {
                FileName = "nvidia-smi",
                Arguments = "--query-gpu=temperature.gpu,utilization.gpu,memory.used,memory.total,power.draw --format=csv,noheader,nounits",
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true,
            };

            if (!proc.Start())
                return _cachedNvidia;

            string output = proc.StandardOutput.ReadToEnd().Trim();
            if (!proc.WaitForExit(1200))
            {
                try { proc.Kill(); } catch { }
                return _cachedNvidia;
            }

            if (proc.ExitCode != 0 || string.IsNullOrWhiteSpace(output))
                return _cachedNvidia;

            var firstLine = output.Split('\n', StringSplitOptions.RemoveEmptyEntries)[0];
            var parts = firstLine.Split(',').Select(s => s.Trim()).ToArray();
            if (parts.Length < 5)
                return _cachedNvidia;

            int? temp = ParseInt(parts[0]);
            double? load = ParseDouble(parts[1]);
            double? vramUsed = ParseDouble(parts[2]) is double mu ? Math.Round(mu / 1024.0, 2) : null;
            double? vramTotal = ParseDouble(parts[3]) is double mt ? Math.Round(mt / 1024.0, 1) : null;
            double? power = ParseDouble(parts[4]) is double pw ? Math.Round(pw, 1) : null;

            _cachedNvidia = new NvidiaMetrics(temp, load, power, vramUsed, vramTotal);
        }
        catch
        {
            // Keep last valid sample silently if nvidia-smi is temporarily unavailable.
        }

        return _cachedNvidia;
    }

    private static int? ParseInt(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw) || raw.Contains("N/A", StringComparison.OrdinalIgnoreCase))
            return null;
        return int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out int v) ? v : null;
    }

    private static double? ParseDouble(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw) || raw.Contains("N/A", StringComparison.OrdinalIgnoreCase))
            return null;
        return double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out double v) ? v : null;
    }
}
