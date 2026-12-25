using FluentAssertions;
using PLCUnifiedSimulator.Core;
using PLCUnifiedSimulator.Protocols.Mitsubishi;
using PLCUnifiedSimulator.Simulators;
using Xunit;

namespace PLCUnifiedSimulator.Tests;

/// <summary>
/// シミュレータのデバイス挙動（タイマ・カウンタの自動動作）のテスト (#27)。
/// 決定性のため <see cref="PLCSimulatorBase.TickOnce"/> で手動ティックし、
/// 実ティックループの検証のみ実際の時間待ちを行う。
/// </summary>
public class DeviceBehaviorTests
{
    private static MitsubishiMCSimulator NewSimulator() => new(MitsubishiPLCSeries.QJ71E71_Binary_Station1);

    private static void WriteWord(PLCSimulatorBase sim, string type, int number, int value)
        => sim.SetDeviceValue(new PLCAddress(type, number), BitConverter.GetBytes((ushort)value));

    private static int ReadWord(PLCSimulatorBase sim, string type, int number)
    {
        var bytes = sim.GetDeviceValue(new PLCAddress(type, number));
        return bytes != null && bytes.Length >= 2 ? BitConverter.ToUInt16(bytes, 0) : 0;
    }

    [Fact]
    public void Timer_CountsDownAndSetsContact()
    {
        using var sim = NewSimulator();

        WriteWord(sim, "TN", 1, 3); // 設定値 = 3
        WriteWord(sim, "TC", 1, 1); // コイル ON

        ReadWord(sim, "TN", 1).Should().Be(3);
        ReadWord(sim, "TS", 1).Should().Be(0);

        sim.TickOnce();
        ReadWord(sim, "TN", 1).Should().Be(2);

        sim.TickOnce();
        ReadWord(sim, "TN", 1).Should().Be(1);

        sim.TickOnce();
        ReadWord(sim, "TN", 1).Should().Be(0, "3 ティックで現在値は 0 になるはず");
        ReadWord(sim, "TS", 1).Should().Be(1, "現在値 0 で接点 TS1 が立つはず");
    }

    [Fact]
    public void Timer_CoilOff_ResetsCurrentValueAndContact()
    {
        using var sim = NewSimulator();

        WriteWord(sim, "TN", 1, 5);
        WriteWord(sim, "TC", 1, 1); // 開始（preset=5）

        sim.TickOnce();
        sim.TickOnce();
        ReadWord(sim, "TN", 1).Should().Be(3);

        WriteWord(sim, "TC", 1, 0); // コイル OFF → リセット

        ReadWord(sim, "TN", 1).Should().Be(5, "コイル OFF で現在値は設定値へ戻るはず");
        ReadWord(sim, "TS", 1).Should().Be(0);
    }

    [Fact]
    public void Timer_UsesExplicitPreset_WhenSet()
    {
        using var sim = NewSimulator();

        sim.SetTimerPreset(1, 2); // TN を書かなくても明示設定値を使う
        WriteWord(sim, "TC", 1, 1);

        sim.TickOnce();
        ReadWord(sim, "TN", 1).Should().Be(1);

        sim.TickOnce();
        ReadWord(sim, "TN", 1).Should().Be(0);
        ReadWord(sim, "TS", 1).Should().Be(1);
    }

    [Fact]
    public void Counter_IncrementsOnRisingEdgeAndSetsContact()
    {
        using var sim = NewSimulator();

        sim.SetCounterPreset(1, 3);

        // 立ち上がり 1 回目
        WriteWord(sim, "CC", 1, 1);
        ReadWord(sim, "CN", 1).Should().Be(1);
        WriteWord(sim, "CC", 1, 0);

        // 立ち上がり 2 回目
        WriteWord(sim, "CC", 1, 1);
        ReadWord(sim, "CN", 1).Should().Be(2);
        WriteWord(sim, "CC", 1, 0);

        // 立ち上がり 3 回目 → 設定値到達
        WriteWord(sim, "CC", 1, 1);
        ReadWord(sim, "CN", 1).Should().Be(3);
        ReadWord(sim, "CS", 1).Should().Be(1, "設定値到達で接点 CS1 が立つはず");
    }

    [Fact]
    public void Counter_DoesNotIncrementWithoutRisingEdge()
    {
        using var sim = NewSimulator();

        sim.SetCounterPreset(1, 5);

        WriteWord(sim, "CC", 1, 1); // 立ち上がり → +1
        ReadWord(sim, "CN", 1).Should().Be(1);

        WriteWord(sim, "CC", 1, 1); // 立ち上がりなし → 増加しない
        ReadWord(sim, "CN", 1).Should().Be(1, "立ち上がりでなければ増加しないはず");
    }

    [Fact]
    public void AutoActionDisabled_BehavesLikeStaticMemory()
    {
        using var sim = NewSimulator();
        sim.AutoActionEnabled = false;

        WriteWord(sim, "TN", 1, 3);
        WriteWord(sim, "TC", 1, 1); // 自動動作 OFF なのでタイマは起動しない

        sim.TickOnce();
        sim.TickOnce();

        ReadWord(sim, "TN", 1).Should().Be(3, "自動動作 OFF では現在値は変化しない（静的メモリ）");
        ReadWord(sim, "TS", 1).Should().Be(0, "自動動作 OFF では接点は立たない");
    }

    [Fact]
    public async Task Timer_RealTickLoop_CountsDownOverTime()
    {
        using var sim = NewSimulator();
        sim.TimerResolutionMs = 10;

        WriteWord(sim, "TN", 1, 2);
        await sim.StartAsync(0); // ティックループ開始

        WriteWord(sim, "TC", 1, 1);

        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (DateTime.UtcNow < deadline)
        {
            if (ReadWord(sim, "TS", 1) != 0)
            {
                break;
            }

            await Task.Delay(20);
        }

        ReadWord(sim, "TS", 1).Should().Be(1, "実ティックループにより TN1 が 0 になり TS1 が立つはず");
        ReadWord(sim, "TN", 1).Should().Be(0);

        await sim.StopAsync();
    }
}
