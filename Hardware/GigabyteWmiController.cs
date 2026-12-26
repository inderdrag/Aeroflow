using System.Management;
using System.Security.Principal;

namespace Aeroflow.Hardware;

public sealed record WmiTelemetryRead
{
    public bool Available { get; init; }
    public string Status { get; init; } = "Disconnected";
    public string? Error { get; init; }
    public int? CpuTemp { get; init; }
    public int? GpuTemp1 { get; init; }
    public int? GpuTemp2 { get; init; }
    public int? Thermal1 { get; init; }
    public int? Thermal2 { get; init; }
    public int? Thermal3 { get; init; }
    public int Rpm1 { get; init; }
    public int Rpm2 { get; init; }
    public int Rpm3 { get; init; }
    public int Rpm4 { get; init; }
    public int RawCpuDuty { get; init; }
    public int RawGpuDuty { get; init; }
    public int? RawAutoStatus { get; init; }
    public int? RawFixedStatus { get; init; }
    public int? RawFixedSpeed { get; init; }
    public int? RawStepStatus { get; init; }
}

/// <summary>
/// Direct native Windows WMI ACPI interface for GIGABYTE AORUS 17 XE4.
/// Uses root\WMI GB_WMIACPI_Get and GB_WMIACPI_Set with zero unsigned kernel drivers.
/// </summary>
public sealed class GigabyteWmiController : IDisposable
{
    private const string WmiNamespace = @"root\WMI";
    private readonly object _lock = new();
    private ManagementObject? _getInstance;
    private ManagementObject? _setInstance;
    private string? _lastError;
    private bool _disposed;

    public bool IsElevated { get; }
    public bool IsConnected => _getInstance != null && _setInstance != null;
    public string? LastError => _lastError;

    public GigabyteWmiController()
    {
        IsElevated = CheckIsElevated();
        TryConnect();
    }

    private static bool CheckIsElevated()
    {
        try
        {
            using var identity = WindowsIdentity.GetCurrent();
            var principal = new WindowsPrincipal(identity);
            return principal.IsInRole(WindowsBuiltInRole.Administrator);
        }
        catch
        {
            return false;
        }
    }

    public bool TryConnect()
    {
        lock (_lock)
        {
            if (_getInstance != null && _setInstance != null)
                return true;

            try
            {
                _getInstance?.Dispose();
                _setInstance?.Dispose();
                _getInstance = null;
                _setInstance = null;

                var scope = new ManagementScope(WmiNamespace);
                scope.Connect();

                _getInstance = GetFirstInstance(scope, "GB_WMIACPI_Get");
                _setInstance = GetFirstInstance(scope, "GB_WMIACPI_Set");

                if (_getInstance == null || _setInstance == null)
                {
                    _lastError = "Не найден интерфейс GB_WMIACPI в root\\WMI";
                    return false;
                }

                _lastError = null;
                return true;
            }
            catch (ManagementException ex) when (ex.ErrorCode == ManagementStatus.AccessDenied)
            {
                _lastError = "Требуются права администратора для доступа к GB_WMIACPI";
                return false;
            }
            catch (UnauthorizedAccessException)
            {
                _lastError = "Отказано в доступе к GB_WMIACPI — перезапусти от администратора";
                return false;
            }
            catch (Exception ex)
            {
                _lastError = $"Ошибка WMI: {ex.Message}";
                return false;
            }
        }
    }

    private static ManagementObject? GetFirstInstance(ManagementScope scope, string className)
    {
        using var searcher = new ManagementObjectSearcher(scope, new SelectQuery(className));
        foreach (ManagementObject obj in searcher.Get())
            return obj;
        return null;
    }

    public WmiTelemetryRead ReadAll()
    {
        lock (_lock)
        {
            if (!IsConnected && !TryConnect())
            {
                return new WmiTelemetryRead
                {
                    Available = false,
                    Status = IsElevated ? "WMI недоступен" : "Нужны права администратора",
                    Error = _lastError
                };
            }

            try
            {
                var g = _getInstance!;
                int? cpuTemp = SanitizeTemp(InvokeGetInt(g, "getCpuTemp"));
                int? gpuTemp1 = SanitizeTemp(InvokeGetInt(g, "getGpuTemp1"));
                int? gpuTemp2 = SanitizeTemp(InvokeGetInt(g, "getGpuTemp2"));

                int? t1 = null, t2 = null, t3 = null;
                var thermal = InvokeGetMethod(g, "GetThermalData");
                if (thermal != null)
                {
                    t1 = SanitizeTemp(ToInt(thermal["Thermal1"]));
                    t2 = SanitizeTemp(ToInt(thermal["Thermal2"]));
                    t3 = SanitizeTemp(ToInt(thermal["Thermal3"]));
                }

                int rpm1 = NormalizeRpm(InvokeGetInt(g, "getRpm1"));
                int rpm2 = NormalizeRpm(InvokeGetInt(g, "getRpm2"));
                int rpm3 = NormalizeRpm(InvokeGetInt(g, "getRpm3"));
                int rpm4 = NormalizeRpm(InvokeGetInt(g, "getRpm4"));

                int rawCpuDuty = InvokeGetInt(g, "GetCPUFanDuty") ?? 0;
                int rawGpuDuty = InvokeGetInt(g, "GetGPUFanDuty") ?? 0;
                int? rawAuto = InvokeGetInt(g, "GetAutoFanStatus");
                int? rawFixed = InvokeGetInt(g, "GetFixedFanStatus");
                int? rawFixedSpeed = InvokeGetInt(g, "GetFixedFanSpeed");
                int? rawStep = InvokeGetInt(g, "GetStepFanStatus");

                _lastError = null;
                return new WmiTelemetryRead
                {
                    Available = true,
                    Status = "GB_WMIACPI подключён",
                    CpuTemp = cpuTemp,
                    GpuTemp1 = gpuTemp1,
                    GpuTemp2 = gpuTemp2,
                    Thermal1 = t1,
                    Thermal2 = t2,
                    Thermal3 = t3,
                    Rpm1 = rpm1,
                    Rpm2 = rpm2,
                    Rpm3 = rpm3,
                    Rpm4 = rpm4,
                    RawCpuDuty = rawCpuDuty,
                    RawGpuDuty = rawGpuDuty,
                    RawAutoStatus = rawAuto,
                    RawFixedStatus = rawFixed,
                    RawFixedSpeed = rawFixedSpeed,
                    RawStepStatus = rawStep,
                };
            }
            catch (Exception ex)
            {
                _lastError = $"Сбой чтения WMI: {ex.Message}";
                _getInstance?.Dispose();
                _setInstance?.Dispose();
                _getInstance = null;
                _setInstance = null;
                return new WmiTelemetryRead
                {
                    Available = false,
                    Status = "Связь с WMI потеряна",
                    Error = _lastError
                };
            }
        }
    }

    public (bool Ok, int RawValue, string? Error) ApplyManualSpeed(int percent, string dutyScale, string controlMethod)
    {
        percent = Math.Clamp(percent, 0, 100);
        int maxVal = dutyScale switch
        {
            "255" => 255,
            "100" => 100,
            _ => 229, // Standard Gigabyte AORUS 12th-gen EC max duty (0xE5)
        };
        byte rawVal = (byte)Math.Clamp((int)Math.Round(percent / 100.0 * maxVal), 0, maxVal);

        lock (_lock)
        {
            if (!IsConnected && !TryConnect())
                return (false, 0, _lastError ?? "WMI не подключён");

            try
            {
                var s = _setInstance!;

                if (string.Equals(controlMethod, "dual", StringComparison.OrdinalIgnoreCase))
                {
                    TryInvokeSet(s, "SetAutoFanStatus", 0);
                    TryInvokeSet(s, "SetStepFanStatus", 0);
                    TryInvokeSet(s, "SetFixedFanStatus", 1);
                    TryInvokeSet(s, "SetFanAdjustStatus", 1);
                    bool okCpu = TryInvokeSet(s, "SetFanSpeed", rawVal);
                    bool okGpu = TryInvokeSet(s, "SetGPUFanDuty", rawVal);
                    bool okFix = TryInvokeSet(s, "SetFixedFanSpeed", rawVal);
                    if (!okCpu && !okGpu && !okFix)
                        return (false, rawVal, "Методы управления скоростью отклонены EC");
                }
                else
                {
                    // Standard Gigabyte AORUS 17 XE4 fixed manual control sequence
                    TryInvokeSet(s, "SetAutoFanStatus", 0);
                    TryInvokeSet(s, "SetStepFanStatus", 0);
                    TryInvokeSet(s, "SetFanAdjustStatus", 1);
                    TryInvokeSet(s, "SetFixedFanStatus", 1);
                    bool okFix = TryInvokeSet(s, "SetFixedFanSpeed", rawVal);
                    if (!okFix)
                    {
                        bool fallback = TryInvokeSet(s, "SetFanSpeed", rawVal);
                        TryInvokeSet(s, "SetGPUFanDuty", rawVal);
                        if (!fallback)
                            return (false, rawVal, "EC не принял SetFixedFanSpeed");
                    }
                }

                _lastError = null;
                return (true, rawVal, null);
            }
            catch (Exception ex)
            {
                _lastError = $"Ошибка записи скорости: {ex.Message}";
                return (false, rawVal, _lastError);
            }
        }
    }

    public (bool Ok, string? Error) RestoreFirmwareAuto()
    {
        lock (_lock)
        {
            if (!IsConnected && !TryConnect())
                return (false, _lastError ?? "WMI не подключён");

            try
            {
                var s = _setInstance!;
                TryInvokeSet(s, "SetFixedFanStatus", 0);
                TryInvokeSet(s, "SetStepFanStatus", 0);
                TryInvokeSet(s, "SetFanAdjustStatus", 0);
                bool ok = TryInvokeSet(s, "SetAutoFanStatus", 1);
                _lastError = ok ? null : "Не удалось активировать SetAutoFanStatus(1)";
                return (ok, _lastError);
            }
            catch (Exception ex)
            {
                _lastError = $"Ошибка возврата в Авто: {ex.Message}";
                return (false, _lastError);
            }
        }
    }

    private static ManagementBaseObject? InvokeGetMethod(ManagementObject instance, string methodName)
    {
        try
        {
            return instance.InvokeMethod(methodName, null, null);
        }
        catch
        {
            return null;
        }
    }

    private static int? InvokeGetInt(ManagementObject instance, string methodName)
    {
        using var res = InvokeGetMethod(instance, methodName);
        if (res == null) return null;
        try
        {
            var data = res["Data"];
            return ToInt(data);
        }
        catch
        {
            return null;
        }
    }

    private static bool TryInvokeSet(ManagementObject instance, string methodName, byte value)
    {
        try
        {
            using var inParams = instance.GetMethodParameters(methodName);
            inParams["Data"] = value;
            using var outParams = instance.InvokeMethod(methodName, inParams, null);
            return outParams != null;
        }
        catch
        {
            return false;
        }
    }

    private static int? ToInt(object? val)
    {
        if (val == null) return null;
        return Convert.ToInt32(val);
    }

    private static int? SanitizeTemp(int? temp)
    {
        if (temp is null) return null;
        if (temp is <= 0 or > 125) return null;
        return temp;
    }

    /// <summary>
    /// Some Gigabyte EC revisions return RPM big-endian (byte-swapped UInt16), while newer XE4 revisions return little-endian.
    /// </summary>
    public static int NormalizeRpm(int? raw)
    {
        if (raw is null or <= 0) return 0;
        int v = raw.Value;
        if (v is >= 100 and <= 9000)
            return v;

        int swapped = ((v & 0xFF) << 8) | ((v >> 8) & 0xFF);
        if (swapped is >= 100 and <= 9000)
            return swapped;

        return v <= 12000 ? v : 0;
    }

    public static int DutyToPercent(int rawDuty, string dutyScale)
    {
        if (rawDuty <= 0) return 0;
        int maxVal = dutyScale switch
        {
            "255" => 255,
            "100" => 100,
            _ => rawDuty > 229 ? 255 : (rawDuty <= 100 && dutyScale == "100" ? 100 : 229),
        };
        return (int)Math.Clamp(Math.Round(rawDuty / (double)maxVal * 100.0), 0, 100);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        lock (_lock)
        {
            _getInstance?.Dispose();
            _setInstance?.Dispose();
            _getInstance = null;
            _setInstance = null;
        }
    }
}
