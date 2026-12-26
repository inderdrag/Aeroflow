using System.Text.Json.Serialization;

namespace Aeroflow.Hardware;

public sealed record CurvePoint(
    [property: JsonPropertyName("temp")] int Temp,
    [property: JsonPropertyName("speed")] int Speed
);

public sealed class FanCurveProfiles
{
    public static readonly Dictionary<string, CurvePoint[]> Curves = new(StringComparer.OrdinalIgnoreCase)
    {
        ["quiet"] =
        [
            new(40, 15),
            new(52, 26),
            new(65, 42),
            new(76, 62),
            new(85, 82),
            new(92, 100),
        ],
        ["balanced"] =
        [
            new(38, 22),
            new(50, 36),
            new(62, 54),
            new(73, 72),
            new(82, 90),
            new(90, 100),
        ],
        ["turbo"] =
        [
            new(35, 38),
            new(48, 56),
            new(60, 74),
            new(70, 88),
            new(80, 100),
        ],
    };

    public static int Evaluate(string profile, double temperature)
    {
        if (!Curves.TryGetValue(profile, out var points) || points.Length == 0)
            points = Curves["balanced"];

        if (temperature <= points[0].Temp) return points[0].Speed;
        if (temperature >= points[^1].Temp) return points[^1].Speed;

        for (int i = 0; i < points.Length - 1; i++)
        {
            var a = points[i];
            var b = points[i + 1];
            if (temperature >= a.Temp && temperature <= b.Temp)
            {
                double t = (temperature - a.Temp) / Math.Max(1.0, b.Temp - a.Temp);
                return (int)Math.Round(a.Speed + (b.Speed - a.Speed) * t);
            }
        }
        return points[^1].Speed;
    }
}

public sealed record TelemetrySnapshot
{
    [JsonPropertyName("timestampMs")] public long TimestampMs { get; init; }
    [JsonPropertyName("deviceName")] public string DeviceName { get; init; } = "GIGABYTE AORUS 17 XE4";
    [JsonPropertyName("cpuName")] public string CpuName { get; init; } = "Intel Core i7-12700H";
    [JsonPropertyName("gpuName")] public string GpuName { get; init; } = "RTX 3070 Ti Laptop";
    [JsonPropertyName("isElevated")] public bool IsElevated { get; init; }
    [JsonPropertyName("wmiAvailable")] public bool WmiAvailable { get; init; }
    [JsonPropertyName("wmiStatus")] public string WmiStatus { get; init; } = "Initializing";
    [JsonPropertyName("lastError")] public string? LastError { get; init; }

    [JsonPropertyName("autoMode")] public bool AutoMode { get; init; } = true;
    [JsonPropertyName("autoStrategy")] public string AutoStrategy { get; init; } = "curve"; // "curve" | "bios"
    [JsonPropertyName("autoProfile")] public string AutoProfile { get; init; } = "balanced"; // "quiet" | "balanced" | "turbo"
    [JsonPropertyName("targetSpeed")] public int TargetSpeed { get; init; }
    [JsonPropertyName("appliedRawSpeed")] public int AppliedRawSpeed { get; init; }
    [JsonPropertyName("dutyScale")] public string DutyScale { get; init; } = "229"; // "229" | "255" | "100"
    [JsonPropertyName("controlMethod")] public string ControlMethod { get; init; } = "fixed"; // "fixed" | "dual"
    [JsonPropertyName("restoreAutoOnExit")] public bool RestoreAutoOnExit { get; init; } = true;

    [JsonPropertyName("cpuTemp")] public int? CpuTemp { get; init; }
    [JsonPropertyName("gpuTemp")] public int? GpuTemp { get; init; }
    [JsonPropertyName("gpuTempWmi")] public int? GpuTempWmi { get; init; }
    [JsonPropertyName("thermal1")] public int? Thermal1 { get; init; }
    [JsonPropertyName("thermal2")] public int? Thermal2 { get; init; }
    [JsonPropertyName("thermal3")] public int? Thermal3 { get; init; }
    [JsonPropertyName("effectiveTemp")] public double EffectiveTemp { get; init; }

    [JsonPropertyName("cpuLoad")] public double CpuLoad { get; init; }
    [JsonPropertyName("gpuLoad")] public double? GpuLoad { get; init; }
    [JsonPropertyName("gpuPowerW")] public double? GpuPowerW { get; init; }
    [JsonPropertyName("gpuVramUsedGb")] public double? GpuVramUsedGb { get; init; }
    [JsonPropertyName("gpuVramTotalGb")] public double? GpuVramTotalGb { get; init; }

    [JsonPropertyName("ramUsedGb")] public double RamUsedGb { get; init; }
    [JsonPropertyName("ramTotalGb")] public double RamTotalGb { get; init; }
    [JsonPropertyName("ramPercent")] public double RamPercent { get; init; }

    [JsonPropertyName("fan1Rpm")] public int Fan1Rpm { get; init; }
    [JsonPropertyName("fan2Rpm")] public int Fan2Rpm { get; init; }
    [JsonPropertyName("fan3Rpm")] public int Fan3Rpm { get; init; }
    [JsonPropertyName("fan4Rpm")] public int Fan4Rpm { get; init; }
    [JsonPropertyName("cpuDutyPct")] public int CpuDutyPct { get; init; }
    [JsonPropertyName("gpuDutyPct")] public int GpuDutyPct { get; init; }
    [JsonPropertyName("rawCpuDuty")] public int RawCpuDuty { get; init; }
    [JsonPropertyName("rawGpuDuty")] public int RawGpuDuty { get; init; }
    [JsonPropertyName("rawAutoStatus")] public int? RawAutoStatus { get; init; }
    [JsonPropertyName("rawFixedStatus")] public int? RawFixedStatus { get; init; }
    [JsonPropertyName("rawFixedSpeed")] public int? RawFixedSpeed { get; init; }
    [JsonPropertyName("rawStepStatus")] public int? RawStepStatus { get; init; }

    [JsonPropertyName("curvePoints")] public CurvePoint[] CurvePoints { get; init; } = [];
    [JsonPropertyName("thermalWarning")] public bool ThermalWarning { get; init; }
}

public sealed record ClientCommand
{
    [JsonPropertyName("type")] public string Type { get; init; } = "";
    [JsonPropertyName("speed")] public int? Speed { get; init; }
    [JsonPropertyName("autoMode")] public bool? AutoMode { get; init; }
    [JsonPropertyName("autoStrategy")] public string? AutoStrategy { get; init; }
    [JsonPropertyName("autoProfile")] public string? AutoProfile { get; init; }
    [JsonPropertyName("dutyScale")] public string? DutyScale { get; init; }
    [JsonPropertyName("controlMethod")] public string? ControlMethod { get; init; }
    [JsonPropertyName("restoreAutoOnExit")] public bool? RestoreAutoOnExit { get; init; }
}
