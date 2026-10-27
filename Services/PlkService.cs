using PlkControl.Constants;

namespace PlkControl.Services;

public enum JoystickZone
{
    None,
    Up,
    NorthEast,
    NorthRightSlow,
    NorthLeftSlow,
    NorthWest,
    East,
    West,
}

public enum ConnectionStatus
{
    Disconnected,
    Connecting,
    Connected,
    Error,
}

public sealed class PlkService : IAsyncDisposable
{
    private readonly ModbusTcpClient _modbus = new();
    private readonly SemaphoreSlim _commandLock = new(1, 1);
    private CancellationTokenSource? _reverseWatchCts;

    private HashSet<ushort> _activeMovementRegisters = new();
    private bool _reverseState;
    private Dictionary<JoystickZone, ushort[]> _zoneRegisters = new();

    public ConnectionStatus Status { get; private set; } = ConnectionStatus.Disconnected;
    public bool ReverseState => _reverseState;

    public event Action<ConnectionStatus>? ConnectionStatusChanged;
    public event Action<bool>? ReverseStateChanged;

    private void RebuildZoneRegisters()
    {
        _zoneRegisters = new Dictionary<JoystickZone, ushort[]>
        {
            [JoystickZone.None] = Array.Empty<ushort>(),
            [JoystickZone.Up] = new[] { ModbusRegisters.Left, ModbusRegisters.Right },
            [JoystickZone.NorthEast] = new[] { ModbusRegisters.Right },
            [JoystickZone.NorthRightSlow] = new[] { ModbusRegisters.TurnRightSlow },
            [JoystickZone.NorthLeftSlow] = new[] { ModbusRegisters.TurnLeftSlow },
            [JoystickZone.NorthWest] = new[] { ModbusRegisters.Left },
            [JoystickZone.East] = new[] { ModbusRegisters.TurnRight },
            [JoystickZone.West] = new[] { ModbusRegisters.TurnLeft },
        };
    }

    public async Task ConnectAsync(CancellationToken ct = default)
    {
        RebuildZoneRegisters();
        SetStatus(ConnectionStatus.Connecting);
        try
        {
            await _modbus.ConnectAsync(
                ModbusConnectionSettings.Host,
                ModbusConnectionSettings.Port,
                ModbusConnectionSettings.RequestTimeoutMs,
                ct);

            SetStatus(ConnectionStatus.Connected);
            await SyncReverseStateAsync(ct);
            StartReverseWatch();
        }
        catch
        {
            SetStatus(ConnectionStatus.Error);
            throw;
        }
    }

    public void Disconnect()
    {
        _reverseWatchCts?.Cancel();
        _modbus.Disconnect();
        SetStatus(ConnectionStatus.Disconnected);
    }

    public async Task SetZoneAsync(JoystickZone zone, CancellationToken ct = default)
    {
        await _commandLock.WaitAsync(ct);
        try
        {
            if (!_zoneRegisters.ContainsKey(zone))
                return;

            var newActive = new HashSet<ushort>(_zoneRegisters[zone]);

            var toDeactivate = _activeMovementRegisters.Except(newActive).ToArray();
            var toActivate = newActive.Except(_activeMovementRegisters).ToArray();

            foreach (var reg in toDeactivate)
                await WriteRegisterSafeAsync(reg, ModbusRegisters.InactiveValue, ct);

            foreach (var reg in toActivate)
                await WriteRegisterSafeAsync(reg, ModbusRegisters.ActiveValue, ct);

            _activeMovementRegisters = newActive;
        }
        finally
        {
            _commandLock.Release();
        }
    }

    public Task StopAsync(CancellationToken ct = default) => SetZoneAsync(JoystickZone.None, ct);

    public async Task ToggleReverseAsync(CancellationToken ct = default)
    {
        await _commandLock.WaitAsync(ct);
        try
        {
            var newValue = !_reverseState;
            await _modbus.WriteSingleRegisterAsync(
                ModbusConnectionSettings.UnitId,
                ModbusRegisters.Reverse,
                newValue ? ModbusRegisters.ActiveValue : ModbusRegisters.InactiveValue,
                ModbusConnectionSettings.RequestTimeoutMs,
                ct);

            _reverseState = newValue;
            ReverseStateChanged?.Invoke(_reverseState);
        }
        catch
        {
            SetStatus(ConnectionStatus.Error);
            throw;
        }
        finally
        {
            _commandLock.Release();
        }
    }

    private async Task WriteRegisterSafeAsync(ushort address, ushort value, CancellationToken ct)
    {
        try
        {
            await _modbus.WriteSingleRegisterAsync(
                ModbusConnectionSettings.UnitId, address, value, ModbusConnectionSettings.RequestTimeoutMs, ct);
        }
        catch
        {
            SetStatus(ConnectionStatus.Error);
            throw;
        }
    }

    private async Task SyncReverseStateAsync(CancellationToken ct)
    {
        var value = await _modbus.ReadHoldingRegisterAsync(
            ModbusConnectionSettings.UnitId, ModbusRegisters.Reverse, ModbusConnectionSettings.RequestTimeoutMs, ct);

        var newState = value == ModbusRegisters.ActiveValue;
        if (newState != _reverseState)
        {
            _reverseState = newState;
            ReverseStateChanged?.Invoke(_reverseState);
        }
    }

    private void StartReverseWatch()
    {
        _reverseWatchCts?.Cancel();
        _reverseWatchCts = new CancellationTokenSource();
        var token = _reverseWatchCts.Token;

        _ = Task.Run(async () =>
        {
            while (!token.IsCancellationRequested)
            {
                try
                {
                    await Task.Delay(ModbusConnectionSettings.ReversePollIntervalMs, token);
                    if (token.IsCancellationRequested) break;

                    await _commandLock.WaitAsync(token);
                    try
                    {
                        await SyncReverseStateAsync(token);
                        if (Status != ConnectionStatus.Connected)
                            SetStatus(ConnectionStatus.Connected);
                    }
                    finally
                    {
                        _commandLock.Release();
                    }
                }
                catch (OperationCanceledException)
                {
                }
                catch
                {
                    SetStatus(ConnectionStatus.Error);
                }
            }
        }, token);
    }

    private void SetStatus(ConnectionStatus status)
    {
        if (Status == status) return;
        Status = status;
        ConnectionStatusChanged?.Invoke(status);
    }

    public async ValueTask DisposeAsync()
    {
        _reverseWatchCts?.Cancel();
        await _modbus.DisposeAsync();
        _commandLock.Dispose();
    }
}
