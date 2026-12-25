using System.Collections.Concurrent;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using PLCUnifiedSimulator.Core;
using PLCUnifiedSimulator.Protocols.Mitsubishi;
using PLCUnifiedSimulator.Simulators;
using Xunit;

namespace PLCUnifiedSimulator.Tests;

/// <summary>
/// クライアント側監視 API（周期読み取り・差分検知・エラー通知）のテスト (#30)。
/// シミュレータはポート 0（エフェメラル）で起動し、接続済みプロトコルに対して <see cref="PLCMonitor"/> を使う。
/// </summary>
public class MonitorTests : TestBase
{
    private const int IntervalMs = 30;

    private static short ToShort(PLCData data) => data.GetValue<short>();

    private static byte[] Word(int value) => BitConverter.GetBytes((short)value);

    private static (MitsubishiMCSimulator Simulator, MitsubishiMCProtocol Protocol) StartConnected()
    {
        var simulator = new MitsubishiMCSimulator(MitsubishiPLCSeries.QJ71E71_Binary_Station1);
        simulator.StartAsync(0).GetAwaiter().GetResult();
        var port = simulator.TcpPort;

        var protocol = new MitsubishiMCProtocol(MitsubishiPLCSeries.QJ71E71_Binary_Station1)
        {
            RequestTimeout = TimeSpan.FromMilliseconds(300),
        };
        protocol.ConnectAsync("127.0.0.1", port).GetAwaiter().GetResult().Should().BeTrue();
        return (simulator, protocol);
    }

    [Fact]
    public async Task Watch_DetectsChange_OnlyOnChange()
    {
        var (simulator, protocol) = StartConnected();
        var address = new PLCAddress("D", 100, 1);
        simulator.SetDeviceValue(address, Word(100));

        await using var monitor = new PLCMonitor(protocol, NullLogger.Instance);
        var initial = new TaskCompletionSource<PLCData>(TaskCreationOptions.RunContinuationsAsynchronously);
        var changedTcs = new TaskCompletionSource<PLCData>(TaskCreationOptions.RunContinuationsAsynchronously);
        bool gotInitial = false;

        var subscription = monitor.Watch([address], TimeSpan.FromMilliseconds(IntervalMs), data =>
        {
            var value = ToShort(data);
            if (!gotInitial && value == 100)
            {
                gotInitial = true;
                initial.TrySetResult(data);
            }
            else if (value == 200)
            {
                changedTcs.TrySetResult(data);
            }

            return Task.CompletedTask;
        });

        // 初回ポーリングで現在値（100）が通知される
        var first = await initial.Task.WaitAsync(TimeSpan.FromSeconds(5));
        ToShort(first).Should().Be(100, "初回は現在値が通知される");

        simulator.SetDeviceValue(address, Word(200));

        var changed = await changedTcs.Task.WaitAsync(TimeSpan.FromSeconds(5));
        ToShort(changed).Should().Be(200);
        changed.Address.ToString().Should().Be("D100");

        subscription.Dispose();
        await protocol.DisconnectAsync();
        simulator.Dispose();
    }

    [Fact]
    public async Task Watch_NoChange_NoCallback()
    {
        var (simulator, protocol) = StartConnected();
        var address = new PLCAddress("D", 101, 1);
        simulator.SetDeviceValue(address, Word(1234));

        await using var monitor = new PLCMonitor(protocol, NullLogger.Instance);
        int count = 0;
        var firstSeen = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

        var subscription = monitor.Watch([address], TimeSpan.FromMilliseconds(IntervalMs), _ =>
        {
            if (Interlocked.Increment(ref count) == 1)
            {
                firstSeen.TrySetResult(true);
            }

            return Task.CompletedTask;
        });

        // 初回の現在値は通知される
        await firstSeen.Task.WaitAsync(TimeSpan.FromSeconds(5));

        // 値が変わらなければ以降は通知されない
        await Task.Delay(IntervalMs * 6);
        Volatile.Read(ref count).Should().Be(1, "初回の現在値のみ通知され、変化がなければ以降通知されない");

        subscription.Dispose();
        await protocol.DisconnectAsync();
        simulator.Dispose();
    }

    [Fact]
    public async Task Watch_MultipleAddresses_DetectsEachChange()
    {
        var (simulator, protocol) = StartConnected();
        var d100 = new PLCAddress("D", 100, 1);
        var d200 = new PLCAddress("D", 200, 1);
        simulator.SetDeviceValue(d100, Word(1));
        simulator.SetDeviceValue(d200, Word(1));

        await using var monitor = new PLCMonitor(protocol, NullLogger.Instance);
        var changedKeys = new ConcurrentBag<string>();
        var tcs = new TaskCompletionSource<PLCData>(TaskCreationOptions.RunContinuationsAsynchronously);

        var subscription = monitor.Watch([d100, d200], TimeSpan.FromMilliseconds(IntervalMs), data =>
        {
            changedKeys.Add(data.Address.ToString());
            if (data.Address.Address == 200 && ToShort(data) == 2)
            {
                tcs.TrySetResult(data);
            }

            return Task.CompletedTask;
        });

        // 初回で両アドレスの現在値が通知される
        await Task.Delay(IntervalMs * 4);
        changedKeys.Should().Contain("D100");
        changedKeys.Should().Contain("D200");

        simulator.SetDeviceValue(d200, Word(2)); // D200 のみ変更

        var changed = await tcs.Task.WaitAsync(TimeSpan.FromSeconds(5));
        ToShort(changed).Should().Be(2);
        changedKeys.Should().Contain("D200");
        changedKeys.Count(k => k == "D100").Should().Be(1, "変更されていない D100 は初回のみ通知");

        subscription.Dispose();
        await protocol.DisconnectAsync();
        simulator.Dispose();
    }

    [Fact]
    public async Task ObserveAsync_YieldsChangedValues()
    {
        var (simulator, protocol) = StartConnected();
        var address = new PLCAddress("D", 300, 1);
        simulator.SetDeviceValue(address, Word(100));

        await using var monitor = new PLCMonitor(protocol, NullLogger.Instance);
        using var cts = new CancellationTokenSource();
        var collected = new List<short>();
        var gate = new object();

        var consumeTask = Task.Run(async () =>
        {
            await foreach (var data in monitor.ObserveAsync([address], TimeSpan.FromMilliseconds(IntervalMs), cts.Token))
            {
                lock (gate)
                {
                    collected.Add(ToShort(data));
                }
            }
        });

        await Task.Delay(IntervalMs * 4); // ベースライン（100）を確立
        simulator.SetDeviceValue(address, Word(200));

        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (DateTime.UtcNow < deadline)
        {
            bool has;
            lock (gate)
            {
                has = collected.Contains((short)200);
            }

            if (has)
            {
                break;
            }

            await Task.Delay(20);
        }

        cts.Cancel();
        await consumeTask;

        lock (gate)
        {
            collected.Should().Contain((short)100, "初回の現在値が流れる");
            collected.Should().Contain((short)200, "変化した値が流れ込むはず");
        }

        await protocol.DisconnectAsync();
        simulator.Dispose();
    }

    [Fact]
    public async Task Monitor_PlcStopped_RaisesError_DoesNotThrow()
    {
        var (simulator, protocol) = StartConnected();
        var address = new PLCAddress("D", 400, 1);
        simulator.SetDeviceValue(address, Word(1));

        await using var monitor = new PLCMonitor(protocol, NullLogger.Instance);
        int errorCount = 0;
        monitor.ReadError += (_, _) => Interlocked.Increment(ref errorCount);

        var subscription = monitor.Watch([address], TimeSpan.FromMilliseconds(IntervalMs), _ => Task.CompletedTask);

        await Task.Delay(IntervalMs * 2); // ベースライン確立
        Volatile.Read(ref errorCount).Should().Be(0);

        // 監視中に PLC を停止 → 例外で落ちず、エラー通知される (#30)
        await simulator.StopAsync();

        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (DateTime.UtcNow < deadline && Volatile.Read(ref errorCount) == 0)
        {
            await Task.Delay(20);
        }

        Volatile.Read(ref errorCount).Should().BeGreaterThan(0, "PLC 停止後は読み取りエラーが通知されるはず");

        // 監視ループは生存している（Dispose が例外なく完了する）
        subscription.Dispose();
        await protocol.DisconnectAsync();
    }

    [Fact]
    public async Task Watch_InvalidInterval_Throws()
    {
        var (simulator, protocol) = StartConnected();
        await using var monitor = new PLCMonitor(protocol, NullLogger.Instance);
        var address = new PLCAddress("D", 500, 1);

        Assert.Throws<ArgumentOutOfRangeException>(() =>
            monitor.Watch([address], TimeSpan.Zero, _ => Task.CompletedTask));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            monitor.Watch([address], TimeSpan.FromSeconds(-1), _ => Task.CompletedTask));

        simulator.Dispose();
    }

    [Fact]
    public async Task ObserveAsync_InvalidInterval_Throws()
    {
        var (simulator, protocol) = StartConnected();
        await using var monitor = new PLCMonitor(protocol, NullLogger.Instance);
        var address = new PLCAddress("D", 501, 1);

        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(async () =>
        {
            await foreach (var _ in monitor.ObserveAsync([address], TimeSpan.Zero))
            {
            }
        });

        simulator.Dispose();
    }

    [Fact]
    public async Task Dispose_StopsPolling()
    {
        var (simulator, protocol) = StartConnected();
        var address = new PLCAddress("D", 600, 1);
        simulator.SetDeviceValue(address, Word(100));

        await using var monitor = new PLCMonitor(protocol, NullLogger.Instance);
        int count = 0;

        var subscription = monitor.Watch([address], TimeSpan.FromMilliseconds(IntervalMs), _ =>
        {
            Interlocked.Increment(ref count);
            return Task.CompletedTask;
        });

        // 初回の現在値が通知されるのを待つ
        await Task.Delay(IntervalMs * 4);
        int afterInitial = Volatile.Read(ref count);
        afterInitial.Should().Be(1, "初回の現在値が通知される");

        subscription.Dispose();

        // Dispose 後の変更は通知されない
        simulator.SetDeviceValue(address, Word(200));
        await Task.Delay(IntervalMs * 4);
        Volatile.Read(ref count).Should().Be(afterInitial, "Dispose 後はポーリングしない");

        await protocol.DisconnectAsync();
        simulator.Dispose();
    }
}
