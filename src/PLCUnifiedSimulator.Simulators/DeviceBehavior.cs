namespace PLCUnifiedSimulator.Simulators;

using PLCUnifiedSimulator.Core;

/// <summary>
/// 挙動を持つデバイス（タイマ・カウンタ）のインターフェース (#27)。
/// </summary>
public interface IDeviceBehavior
{
    /// <summary>
    /// コイルデバイスへの書き込み時に呼ばれます。
    /// </summary>
    void OnWrite(PLCSimulatorBase simulator, PLCAddress address, byte[] value);

    /// <summary>
    /// ティック（分解能の経過）ごとに呼ばれます。
    /// </summary>
    void OnTick(PLCSimulatorBase simulator, TimeSpan elapsed);
}

/// <summary>
/// 三菱タイマ (コイル TC / 現在値 TN / 接点 TS) 相当の挙動 (#27)。
/// コイル ON で現在値 (TN) を設定値から 1 ティックごとに減算し、0 で接点 (TS) を ON。
/// コイル OFF で現在値を設定値へ戻し接点を OFF（リセット）。
/// </summary>
public sealed class TimerBehavior : IDeviceBehavior
{
    private readonly int _number;
    private int? _explicitPreset;
    private int _preset;
    private int _current;
    private bool _running;
    private bool _contact;

    public TimerBehavior(int number)
    {
        _number = number;
    }

    /// <summary>
    /// 設定値を明示的に指定します。未指定時はコイル ON 時点の TN 値を設定値として採用します。
    /// </summary>
    public void SetPreset(int preset) => _explicitPreset = preset;

    /// <summary>設定値。</summary>
    public int Preset => _explicitPreset ?? _preset;

    /// <summary>現在値。</summary>
    public int Current => _current;

    /// <summary>接点状態。</summary>
    public bool Contact => _contact;

    public void OnWrite(PLCSimulatorBase simulator, PLCAddress address, byte[] value)
    {
        var on = value.Length >= 2 && BitConverter.ToUInt16(value, 0) != 0;

        if (on)
        {
            if (!_running)
            {
                _preset = _explicitPreset ?? ReadWord(simulator, "TN", _number);
                _current = _preset;
                _running = true;
                _contact = false;
                WriteWord(simulator, "TN", _number, _current);
                WriteWord(simulator, "TS", _number, 0);
            }
        }
        else
        {
            // コイル OFF → リセット
            _running = false;
            _current = _preset;
            _contact = false;
            WriteWord(simulator, "TN", _number, _current);
            WriteWord(simulator, "TS", _number, 0);
        }
    }

    public void OnTick(PLCSimulatorBase simulator, TimeSpan elapsed)
    {
        if (!_running || _current <= 0)
        {
            return;
        }

        _current--;
        WriteWord(simulator, "TN", _number, _current);

        if (_current <= 0)
        {
            _contact = true;
            _running = false;
            WriteWord(simulator, "TS", _number, 1);
        }
    }

    private static int ReadWord(PLCSimulatorBase simulator, string type, int number)
    {
        var bytes = simulator.GetDeviceValue(new PLCAddress(type, number));
        return bytes != null && bytes.Length >= 2 ? BitConverter.ToInt16(bytes, 0) : 0;
    }

    private static void WriteWord(PLCSimulatorBase simulator, string type, int number, int value)
    {
        simulator.SetDeviceValue(new PLCAddress(type, number), BitConverter.GetBytes((ushort)value));
    }
}

/// <summary>
/// 三菱カウンタ (コイル CC / 現在値 CN / 接点 CS) 相当の挙動 (#27)。
/// コイルの立ち上がりで現在値 (CN) を +1 し、設定値に達すると接点 (CS) を ON。
/// </summary>
public sealed class CounterBehavior : IDeviceBehavior
{
    private readonly int _number;
    private int _preset;
    private int _current;
    private bool _prevCoil;
    private bool _contact;

    public CounterBehavior(int number)
    {
        _number = number;
    }

    /// <summary>
    /// 設定値を指定します。
    /// </summary>
    public void SetPreset(int preset) => _preset = preset;

    /// <summary>設定値。</summary>
    public int Preset => _preset;

    /// <summary>現在値。</summary>
    public int Current => _current;

    /// <summary>接点状態。</summary>
    public bool Contact => _contact;

    public void OnWrite(PLCSimulatorBase simulator, PLCAddress address, byte[] value)
    {
        var on = value.Length >= 2 && BitConverter.ToUInt16(value, 0) != 0;

        if (on && !_prevCoil) // 立ち上がりエッジ
        {
            if (_current < _preset)
            {
                _current++;
                WriteWord(simulator, "CN", _number, _current);
            }

            if (_preset > 0 && _current >= _preset)
            {
                _contact = true;
                WriteWord(simulator, "CS", _number, 1);
            }
        }

        _prevCoil = on;
    }

    public void OnTick(PLCSimulatorBase simulator, TimeSpan elapsed)
    {
        // カウンタは時間では動作しない（コイルの立ち上がりで動作）
    }

    private static void WriteWord(PLCSimulatorBase simulator, string type, int number, int value)
    {
        simulator.SetDeviceValue(new PLCAddress(type, number), BitConverter.GetBytes((ushort)value));
    }
}
