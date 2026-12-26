using System.Diagnostics;

namespace Aeroflow.Hardware;

public sealed class FanService : IDisposable
{
    private readonly GigabyteWmiController _wmi = new();
    private readonly SystemMetricsReader _sys = new();
    private readonly object _stateLock = new();
    private CancellationTokenSource? _cts;
    private Task? _loopTask;

    private bool _autoMode = true;
    private string _autoStrategy = "curve"; // "curve" | "bios"
    private string _autoProfile = "balanced"; // "quiet" | "balanced" | "turbo"
    private int _manualTargetSpeed = 45;
    private int _currentTargetSpeed = 45;
    private int _lastAppliedSpeed = -1;
    private int _lastAppliedRaw;
    private DateTime _lastApplyUtc = DateTime.MinValue;
    private string _dutyScale = "229"; // "229" | "255" | "100"
    private string _controlMethod = "fixed"; // "fixed" | "dual"
    private bool _restoreAutoOnExit = true;
    private double _smoothedTemp = 48.0;
    private bool _hasTempSample;
    private string? _lastCommandError;
    private bool _forceApplyNow;
    private bool _disposed;

    public event Action<TelemetrySnapshot>? TelemetryUpdated;

    public void Start()
    {
        if (_loopTask != null) return;
        _cts = new CancellationTokenSource();
        _loopTask = Task.Run(() => RunLoopAsync(_cts.Token));
    }

    public void HandleCommand(ClientCommand cmd)
    {
        lock (_stateLock)
        {
            switch (cmd.Type)
            {
                case "setSpeed":
                    if (cmd.Speed.HasValue)
                    {
                        _manualTargetSpeed = Math.Clamp(cmd.Speed.Value, 0, 100);
                        _autoMode = false;
                        _currentTargetSpeed = _manualTargetSpeed;
                        _forceApplyNow = true;
                    }
                    break;

                case "setAutoMode":
                    if (cmd.AutoMode.HasValue)
                    {
                        _autoMode = cmd.AutoMode.Value;
                        _forceApplyNow = true;
                        if (!_autoMode)
                            _currentTargetSpeed = _manualTargetSpeed;
                    }
                    break;

                case "setAutoStrategy":
                    if (cmd.AutoStrategy is "curve" or "bios")
                    {
                        _autoStrategy = cmd.AutoStrategy;
                        _forceApplyNow = true;
                    }
                    break;

                case "setAutoProfile":
                    if (cmd.AutoProfile is "quiet" or "balanced" or "turbo")
                    {
                        _autoProfile = cmd.AutoProfile;
                        _autoMode = true;
                        _autoStrategy = "curve";
                        _forceApplyNow = true;
                    }
                    break;

                case "setDutyScale":
                    if (cmd.DutyScale is "229" or "255" or "100")
                    {
                        _dutyScale = cmd.DutyScale;
                        _forceApplyNow = true;
                    }
                    break;

                case "setControlMethod":
                    if (cmd.ControlMethod is "fixed" or "dual")
                    {
                        _controlMethod = cmd.ControlMethod;
                        _forceApplyNow = true;
                    }
                    break;

                case "setRestoreAutoOnExit":
                    if (cmd.RestoreAutoOnExit.HasValue)
                        _restoreAutoOnExit = cmd.RestoreAutoOnExit.Value;
                    break;

                case "resetAuto":
                    _autoMode = true;
                    _autoStrategy = "bios";
                    _forceApplyNow = true;
                    break;

                case "reconnect":
                    _wmi.TryConnect();
                    _forceApplyNow = true;
                    break;
            }
        }

        // Push an immediate responsive update when the user drags the slider or toggles auto
        _ = Task.Run(() =>
        {
            if (!_disposed)
                TickOnce();
        });
    }

    private async Task RunLoopAsync(CancellationToken ct)
    {
        // Initial warm-up read so CPU load delta is ready quickly
        _sys.ReadCpuLoad();
        TickOnce();

        using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(900));
        try
        {
            while (await timer.WaitForNextTickAsync(ct))
            {
                TickOnce();
            }
        }
        catch (OperationCanceledException)
        {
        }
    }

    private void TickOnce()
    {
        try
        {
            var wmi = _wmi.ReadAll();
            var ram = _sys.ReadRam();
            double cpuLoad = _sys.ReadCpuLoad();
            var nv = _sys.ReadNvidia();

            int? cpuTemp = wmi.CpuTemp ?? wmi.Thermal1;
            int? gpuTemp = nv.TempC ?? wmi.GpuTemp1 ?? wmi.GpuTemp2;

            double instantTemp = 45.0;
            if (cpuTemp.HasValue && gpuTemp.HasValue)
                instantTemp = Math.Max(cpuTemp.Value, gpuTemp.Value);
            else if (cpuTemp.HasValue)
                instantTemp = cpuTemp.Value;
            else if (gpuTemp.HasValue)
                instantTemp = gpuTemp.Value;

            bool autoMode;
            string autoStrategy;
            string autoProfile;
            int manualTarget;
            string dutyScale;
            string controlMethod;
            bool restoreAutoOnExit;
            bool forceApply;
            int lastApplied;
            DateTime lastApplyUtc;

            lock (_stateLock)
            {
                if (!_hasTempSample)
                {
                    _smoothedTemp = instantTemp;
                    _hasTempSample = true;
                }
                else
                {
                    // Faster response on rising temperatures, gentle decay on cooling (prevents fan hunting)
                    double alpha = instantTemp > _smoothedTemp ? 0.45 : 0.18;
                    _smoothedTemp = _smoothedTemp + (instantTemp - _smoothedTemp) * alpha;
                }

                autoMode = _autoMode;
                autoStrategy = _autoStrategy;
                autoProfile = _autoProfile;
                manualTarget = _manualTargetSpeed;
                dutyScale = _dutyScale;
                controlMethod = _controlMethod;
                restoreAutoOnExit = _restoreAutoOnExit;
                forceApply = _forceApplyNow;
                lastApplied = _lastAppliedSpeed;
                lastApplyUtc = _lastApplyUtc;
                _forceApplyNow = false;
            }

            int cpuDutyPct = GigabyteWmiController.DutyToPercent(wmi.RawCpuDuty, dutyScale);
            int gpuDutyPct = GigabyteWmiController.DutyToPercent(wmi.RawGpuDuty, dutyScale);

            int targetSpeed;
            if (autoMode)
            {
                if (autoStrategy == "bios")
                {
                    // Let firmware EC drive the fans, mirror real duty as slider indicator
                    int biosAvg = (cpuDutyPct > 0 || gpuDutyPct > 0)
                        ? (int)Math.Round((cpuDutyPct + gpuDutyPct) / (cpuDutyPct > 0 && gpuDutyPct > 0 ? 2.0 : 1.0))
                        : FanCurveProfiles.Evaluate(autoProfile, _smoothedTemp);
                    targetSpeed = biosAvg;

                    if (wmi.Available && (forceApply || wmi.RawAutoStatus == 0 || (DateTime.UtcNow - lastApplyUtc).TotalSeconds > 12))
                    {
                        var (ok, err) = _wmi.RestoreFirmwareAuto();
                        lock (_stateLock)
                        {
                            _lastAppliedSpeed = -1;
                            _lastApplyUtc = DateTime.UtcNow;
                            _lastCommandError = ok ? null : err;
                        }
                    }
                }
                else
                {
                    // Smart curve Auto mode driven by real smoothed component temperatures
                    targetSpeed = FanCurveProfiles.Evaluate(autoProfile, _smoothedTemp);
                    bool shouldWrite = forceApply
                        || lastApplied < 0
                        || Math.Abs(targetSpeed - lastApplied) >= 2
                        || (DateTime.UtcNow - lastApplyUtc).TotalSeconds > 4.5;

                    if (wmi.Available && shouldWrite)
                    {
                        var (ok, raw, err) = _wmi.ApplyManualSpeed(targetSpeed, dutyScale, controlMethod);
                        lock (_stateLock)
                        {
                            _lastAppliedSpeed = targetSpeed;
                            _lastAppliedRaw = raw;
                            _lastApplyUtc = DateTime.UtcNow;
                            _lastCommandError = ok ? null : err;
                        }
                    }
                }
            }
            else
            {
                targetSpeed = manualTarget;
                bool shouldWrite = forceApply
                    || lastApplied != targetSpeed
                    || (DateTime.UtcNow - lastApplyUtc).TotalSeconds > 5.0;

                if (wmi.Available && shouldWrite)
                {
                    var (ok, raw, err) = _wmi.ApplyManualSpeed(targetSpeed, dutyScale, controlMethod);
                    lock (_stateLock)
                    {
                        _lastAppliedSpeed = targetSpeed;
                        _lastAppliedRaw = raw;
                        _lastApplyUtc = DateTime.UtcNow;
                        _lastCommandError = ok ? null : err;
                    }
                }
            }

            int appliedRaw;
            string? cmdError;
            lock (_stateLock)
            {
                _currentTargetSpeed = targetSpeed;
                appliedRaw = _lastAppliedRaw;
                cmdError = _lastCommandError;
            }

            bool thermalWarning = (cpuTemp.HasValue && cpuTemp.Value >= 92)
                || (gpuTemp.HasValue && gpuTemp.Value >= 84);

            var curve = FanCurveProfiles.Curves.TryGetValue(autoProfile, out var cp)
                ? cp
                : FanCurveProfiles.Curves["balanced"];

            var snapshot = new TelemetrySnapshot
            {
                TimestampMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
                IsElevated = _wmi.IsElevated,
                WmiAvailable = wmi.Available,
                WmiStatus = wmi.Status,
                LastError = cmdError ?? wmi.Error,

                AutoMode = autoMode,
                AutoStrategy = autoStrategy,
                AutoProfile = autoProfile,
                TargetSpeed = targetSpeed,
                AppliedRawSpeed = appliedRaw,
                DutyScale = dutyScale,
                ControlMethod = controlMethod,
                RestoreAutoOnExit = restoreAutoOnExit,

                CpuTemp = cpuTemp,
                GpuTemp = gpuTemp,
                GpuTempWmi = wmi.GpuTemp1,
                Thermal1 = wmi.Thermal1,
                Thermal2 = wmi.Thermal2,
                Thermal3 = wmi.Thermal3,
                EffectiveTemp = Math.Round(_smoothedTemp, 1),

                CpuLoad = cpuLoad,
                GpuLoad = nv.LoadPct,
                GpuPowerW = nv.PowerW,
                GpuVramUsedGb = nv.VramUsedGb,
                GpuVramTotalGb = nv.VramTotalGb,

                RamUsedGb = ram.UsedGb,
                RamTotalGb = ram.TotalGb,
                RamPercent = ram.Percent,

                Fan1Rpm = wmi.Rpm1,
                Fan2Rpm = wmi.Rpm2,
                Fan3Rpm = wmi.Rpm3,
                Fan4Rpm = wmi.Rpm4,
                CpuDutyPct = cpuDutyPct,
                GpuDutyPct = gpuDutyPct,
                RawCpuDuty = wmi.RawCpuDuty,
                RawGpuDuty = wmi.RawGpuDuty,
                RawAutoStatus = wmi.RawAutoStatus,
                RawFixedStatus = wmi.RawFixedStatus,
                RawFixedSpeed = wmi.RawFixedSpeed,
                RawStepStatus = wmi.RawStepStatus,

                CurvePoints = curve,
                ThermalWarning = thermalWarning,
            };

            TelemetryUpdated?.Invoke(snapshot);
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"TickOnce error: {ex}");
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        try
        {
            _cts?.Cancel();
            _loopTask?.Wait(1500);
        }
        catch { }

        try
        {
            if (_restoreAutoOnExit && _wmi.IsConnected)
                _wmi.RestoreFirmwareAuto();
        }
        catch { }

        _cts?.Dispose();
        _wmi.Dispose();
    }
}
