using System.Net.Sockets;

namespace PlkControl.Services;

/// <summary>
/// Исключение при получении Modbus exception-ответа (код функции с битом 0x80) от устройства.
/// </summary>
public class ModbusException : Exception
{
    public byte ExceptionCode { get; }
    public ModbusException(byte functionCode, byte exceptionCode)
        : base($"Modbus exception: функция 0x{functionCode:X2}, код ошибки 0x{exceptionCode:X2}")
    {
        ExceptionCode = exceptionCode;
    }
}

/// <summary>
/// Простой Modbus TCP master без внешних зависимостей.
/// Поддерживает Write Single Register (0x06) и Read Holding Registers (0x03).
/// Один экземпляр НЕ потокобезопасен для параллельных вызовов —
/// сериализация обеспечивается через SemaphoreSlim внутри.
/// </summary>
public sealed class ModbusTcpClient : IAsyncDisposable
{
    private TcpClient? _client;
    private NetworkStream? _stream;
    private ushort _transactionId;
    private readonly SemaphoreSlim _ioLock = new(1, 1);

    public bool IsConnected => _client is { Connected: true };

    public async Task ConnectAsync(string host, int port, int timeoutMs, CancellationToken ct = default)
    {
        Disconnect();

        var client = new TcpClient();
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(timeoutMs);

        try
        {
            await client.ConnectAsync(host, port, cts.Token);
        }
        catch (OperationCanceledException)
        {
            client.Dispose();
            throw new TimeoutException($"Не удалось подключиться к {host}:{port} за {timeoutMs} мс");
        }

        _client = client;
        _stream = client.GetStream();
    }

    public void Disconnect()
    {
        try { _stream?.Dispose(); } catch { /* ignore */ }
        try { _client?.Dispose(); } catch { /* ignore */ }
        _stream = null;
        _client = null;
    }

    /// <summary>Функция 0x06 — Write Single Register.</summary>
    public async Task WriteSingleRegisterAsync(byte unitId, ushort address, ushort value, int timeoutMs, CancellationToken ct = default)
    {
        await _ioLock.WaitAsync(ct);
        try
        {
            var txId = NextTransactionId();
            var request = BuildRequest(txId, unitId, functionCode: 0x06, payload: BuildPayload(address, value));
            await SendAndReceiveAsync(request, txId, unitId, expectedFunctionCode: 0x06, timeoutMs, ct);
        }
        finally
        {
            _ioLock.Release();
        }
    }

    /// <summary>Функция 0x03 — Read Holding Registers (читает один регистр).</summary>
    public async Task<ushort> ReadHoldingRegisterAsync(byte unitId, ushort address, int timeoutMs, CancellationToken ct = default)
    {
        await _ioLock.WaitAsync(ct);
        try
        {
            var txId = NextTransactionId();
            var payload = BuildPayload(address, 1 /* quantity */);
            var request = BuildRequest(txId, unitId, functionCode: 0x03, payload: payload);
            var response = await SendAndReceiveAsync(request, txId, unitId, expectedFunctionCode: 0x03, timeoutMs, ct);

            int byteCount = response[8];
            if (byteCount < 2)
                throw new InvalidOperationException("Некорректная длина ответа Read Holding Registers");

            return (ushort)((response[9] << 8) | response[10]);
        }
        finally
        {
            _ioLock.Release();
        }
    }

    private ushort NextTransactionId() => unchecked(++_transactionId);

    private static byte[] BuildPayload(ushort a, ushort b)
    {
        return new byte[]
        {
            (byte)(a >> 8), (byte)(a & 0xFF),
            (byte)(b >> 8), (byte)(b & 0xFF),
        };
    }

    private static byte[] BuildRequest(ushort transactionId, byte unitId, byte functionCode, byte[] payload)
    {
        ushort length = (ushort)(1 + 1 + payload.Length);

        var buf = new byte[6 + 1 + 1 + payload.Length];
        buf[0] = (byte)(transactionId >> 8);
        buf[1] = (byte)(transactionId & 0xFF);
        buf[2] = 0x00;
        buf[3] = 0x00;
        buf[4] = (byte)(length >> 8);
        buf[5] = (byte)(length & 0xFF);
        buf[6] = unitId;
        buf[7] = functionCode;
        Array.Copy(payload, 0, buf, 8, payload.Length);
        return buf;
    }

    private async Task<byte[]> SendAndReceiveAsync(byte[] request, ushort expectedTxId, byte expectedUnitId, byte expectedFunctionCode, int timeoutMs, CancellationToken ct)
    {
        if (_stream is null || !IsConnected)
            throw new InvalidOperationException("Нет активного Modbus TCP соединения");

        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(timeoutMs);

        try
        {
            await _stream.WriteAsync(request, cts.Token);

            var header = await ReadExactAsync(7, cts.Token);
            ushort respTxId = (ushort)((header[0] << 8) | header[1]);
            ushort respLength = (ushort)((header[4] << 8) | header[5]);
            byte respUnitId = header[6];

            if (respLength < 2)
                throw new InvalidOperationException("Некорректный ответ Modbus (пустое тело)");

            var body = await ReadExactAsync(respLength - 1, cts.Token);
            var full = new byte[header.Length + body.Length];
            Array.Copy(header, full, header.Length);
            Array.Copy(body, 0, full, header.Length, body.Length);

            byte functionCode = full[7];

            if (respTxId != expectedTxId)
                throw new InvalidOperationException("Несовпадение Transaction ID в ответе Modbus");
            if (respUnitId != expectedUnitId)
                throw new InvalidOperationException("Несовпадение Unit ID в ответе Modbus");

            if ((functionCode & 0x80) != 0)
            {
                byte exceptionCode = full.Length > 8 ? full[8] : (byte)0;
                throw new ModbusException(expectedFunctionCode, exceptionCode);
            }

            if (functionCode != expectedFunctionCode)
                throw new InvalidOperationException($"Неожиданный код функции в ответе: 0x{functionCode:X2}");

            return full;
        }
        catch (OperationCanceledException)
        {
            throw new TimeoutException($"Таймаут Modbus-запроса ({timeoutMs} мс)");
        }
    }

    private async Task<byte[]> ReadExactAsync(int count, CancellationToken ct)
    {
        var buf = new byte[count];
        int offset = 0;
        while (offset < count)
        {
            int read = await _stream!.ReadAsync(buf.AsMemory(offset, count - offset), ct);
            if (read == 0)
                throw new IOException("Соединение с ПЛК закрыто удалённой стороной");
            offset += read;
        }
        return buf;
    }

    public ValueTask DisposeAsync()
    {
        Disconnect();
        _ioLock.Dispose();
        return ValueTask.CompletedTask;
    }
}
