using System.Net;
using System.Net.Sockets;
using System.Text;
using FluentAssertions;
using PLCUnifiedSimulator.Core;
using PLCUnifiedSimulator.Protocols.Mitsubishi;
using PLCUnifiedSimulator.Protocols.Omron;
using PLCUnifiedSimulator.Simulators;
using Xunit;

namespace PLCUnifiedSimulator.Tests.Integration;

/// <summary>
/// クライアント実装とシミュレータを同一プロセスで往復させる統合テスト。
/// 各トランスポート（TCP/UDP）× シリーズ（MC バイナリ/ASCII、FINS）× デバイス種別（ワード/ビット）の
/// マトリクスを網羅し、さらに複数同時接続・再接続・PLC エラーコード・タイムアウトを検出する (#26)。
/// </summary>
/// <remarks>
/// シミュレータはポート 0（エフェメラル）で起動し、バインドされた実ポートを
/// <see cref="PLCSimulatorBase.TcpPort"/> / <see cref="PLCSimulatorBase.UdpPort"/> から取得する。
/// これによりテスト間のポート競合や、前テストの TIME_WAIT による不安定化を回避する。
/// </remarks>
public class RoundTripIntegrationTests : TestBase
{
    #region MC バイナリ（QJ71E71_Binary_Station1）ワード往復

    [Fact]
    public async Task McBinary_Tcp_Should_RoundTrip_WordDevice()
    {
        using var simulator = new MitsubishiMCSimulator(MitsubishiPLCSeries.QJ71E71_Binary_Station1);
        await simulator.StartAsync(0);
        var port = simulator.TcpPort;

        var protocol = new MitsubishiMCProtocol(MitsubishiPLCSeries.QJ71E71_Binary_Station1);
        (await protocol.ConnectAsync("127.0.0.1", port)).Should().BeTrue();
        try
        {
            var address = new PLCAddress("D", 200, 1);
            var value = BitConverter.GetBytes((short)9999);

            (await protocol.WriteAsync(address, value)).Should().BeTrue();
            var read = await protocol.ReadAsync(address);

            read.Should().NotBeNull();
            read!.Data.Should().BeEquivalentTo(value);
        }
        finally
        {
            await protocol.DisconnectAsync();
        }
    }

    [Fact]
    public async Task McBinary_Udp_Should_RoundTrip_WordDevice()
    {
        using var simulator = new MitsubishiMCSimulator(MitsubishiPLCSeries.QJ71E71_Binary_Station1);
        await simulator.StartUdpAsync(0);
        var port = simulator.UdpPort;

        var protocol = new MitsubishiMCProtocol(MitsubishiPLCSeries.QJ71E71_Binary_Station1);
        (await protocol.ConnectUdpAsync("127.0.0.1", port)).Should().BeTrue();
        try
        {
            var address = new PLCAddress("D", 200, 1);
            var value = BitConverter.GetBytes((short)9999);

            (await protocol.WriteAsync(address, value)).Should().BeTrue();
            var read = await protocol.ReadAsync(address);

            read.Should().NotBeNull();
            read!.Data.Should().BeEquivalentTo(value);
        }
        finally
        {
            await protocol.DisconnectAsync();
        }
    }

    #endregion

    #region MC ASCII（QJ71E71_ASCII_Station1）ワード往復

    [Fact]
    public async Task McAscii_Tcp_Should_RoundTrip_WordDevice()
    {
        // ASCII の TCP フレーム境界処理（#26 で修正）を検出する回帰テスト。
        using var simulator = new MitsubishiMCSimulator(MitsubishiPLCSeries.QJ71E71_ASCII_Station1);
        await simulator.StartAsync(0);
        var port = simulator.TcpPort;

        var protocol = new MitsubishiMCProtocol(MitsubishiPLCSeries.QJ71E71_ASCII_Station1);
        (await protocol.ConnectAsync("127.0.0.1", port)).Should().BeTrue();
        try
        {
            var address = new PLCAddress("D", 200, 1);
            var value = BitConverter.GetBytes((short)9999);

            (await protocol.WriteAsync(address, value)).Should().BeTrue();
            var read = await protocol.ReadAsync(address);

            read.Should().NotBeNull();
            read!.Data.Should().BeEquivalentTo(value);
        }
        finally
        {
            await protocol.DisconnectAsync();
        }
    }

    [Fact]
    public async Task McAscii_Udp_Should_RoundTrip_WordDevice()
    {
        using var simulator = new MitsubishiMCSimulator(MitsubishiPLCSeries.QJ71E71_ASCII_Station1);
        await simulator.StartUdpAsync(0);
        var port = simulator.UdpPort;

        var protocol = new MitsubishiMCProtocol(MitsubishiPLCSeries.QJ71E71_ASCII_Station1);
        (await protocol.ConnectUdpAsync("127.0.0.1", port)).Should().BeTrue();
        try
        {
            var address = new PLCAddress("D", 200, 1);
            var value = BitConverter.GetBytes((short)9999);

            (await protocol.WriteAsync(address, value)).Should().BeTrue();
            var read = await protocol.ReadAsync(address);

            read.Should().NotBeNull();
            read!.Data.Should().BeEquivalentTo(value);
        }
        finally
        {
            await protocol.DisconnectAsync();
        }
    }

    #endregion

    #region MC ビットデバイス独立性（M0-M15）

    [Fact]
    public async Task McBinary_Tcp_BitDevices_Should_Be_Independent()
    {
        using var simulator = new MitsubishiMCSimulator(MitsubishiPLCSeries.QJ71E71_Binary_Station1);
        await simulator.StartAsync(0);
        var port = simulator.TcpPort;

        var protocol = new MitsubishiMCProtocol(MitsubishiPLCSeries.QJ71E71_Binary_Station1);
        (await protocol.ConnectAsync("127.0.0.1", port)).Should().BeTrue();
        try
        {
            // M0 のみ ON
            (await protocol.WriteAsync(new PLCAddress("M", 0, 1), new byte[] { 0x01, 0x00 })).Should().BeTrue();
            var m0 = await protocol.ReadAsync(new PLCAddress("M", 0, 1));
            var m1 = await protocol.ReadAsync(new PLCAddress("M", 1, 1));
            ((m0!.Data[0] & 0x01) != 0).Should().BeTrue("M0 は ON であるべき");
            ((m1!.Data[0] & 0x01) != 0).Should().BeFalse("M1 は OFF のままであるべき");

            // M1 を ON にしても M0 は保持される
            (await protocol.WriteAsync(new PLCAddress("M", 1, 1), new byte[] { 0x01, 0x00 })).Should().BeTrue();
            var m0After = await protocol.ReadAsync(new PLCAddress("M", 0, 1));
            ((m0After!.Data[0] & 0x01) != 0).Should().BeTrue("M1 書き込み後も M0 は ON のままであるべき");
        }
        finally
        {
            await protocol.DisconnectAsync();
        }
    }

    [Fact]
    public async Task McBinary_Udp_BitDevices_Should_Be_Independent()
    {
        using var simulator = new MitsubishiMCSimulator(MitsubishiPLCSeries.QJ71E71_Binary_Station1);
        await simulator.StartUdpAsync(0);
        var port = simulator.UdpPort;

        var protocol = new MitsubishiMCProtocol(MitsubishiPLCSeries.QJ71E71_Binary_Station1);
        (await protocol.ConnectUdpAsync("127.0.0.1", port)).Should().BeTrue();
        try
        {
            (await protocol.WriteAsync(new PLCAddress("M", 0, 1), new byte[] { 0x01, 0x00 })).Should().BeTrue();
            var m0 = await protocol.ReadAsync(new PLCAddress("M", 0, 1));
            var m1 = await protocol.ReadAsync(new PLCAddress("M", 1, 1));
            ((m0!.Data[0] & 0x01) != 0).Should().BeTrue("M0 は ON であるべき");
            ((m1!.Data[0] & 0x01) != 0).Should().BeFalse("M1 は OFF のままであるべき");

            (await protocol.WriteAsync(new PLCAddress("M", 1, 1), new byte[] { 0x01, 0x00 })).Should().BeTrue();
            var m0After = await protocol.ReadAsync(new PLCAddress("M", 0, 1));
            ((m0After!.Data[0] & 0x01) != 0).Should().BeTrue("M1 書き込み後も M0 は ON のままであるべき");
        }
        finally
        {
            await protocol.DisconnectAsync();
        }
    }

    #endregion

    #region FINS（DM / W）往復

    [Fact]
    public async Task Fins_Tcp_Should_RoundTrip_DM_And_W()
    {
        using var simulator = new OmronFINSSimulator();
        await simulator.StartAsync(0);
        var port = simulator.TcpPort;

        var protocol = new OmronFINSProtocol();
        (await protocol.ConnectAsync("127.0.0.1", port)).Should().BeTrue();
        try
        {
            // DM（データメモリ）
            var dmAddress = new PLCAddress("DM", 200, 1);
            var dmValue = BitConverter.GetBytes((short)12345);
            (await protocol.WriteAsync(dmAddress, dmValue)).Should().BeTrue();
            var dmRead = await protocol.ReadAsync(dmAddress);
            dmRead.Should().NotBeNull();
            dmRead!.Data.Should().BeEquivalentTo(dmValue);

            // W（作業領域）
            var wAddress = new PLCAddress("W", 100, 1);
            var wValue = BitConverter.GetBytes((short)6789);
            (await protocol.WriteAsync(wAddress, wValue)).Should().BeTrue();
            var wRead = await protocol.ReadAsync(wAddress);
            wRead.Should().NotBeNull();
            wRead!.Data.Should().BeEquivalentTo(wValue);
        }
        finally
        {
            await protocol.DisconnectAsync();
        }
    }

    [Fact]
    public async Task Fins_Udp_Should_RoundTrip_DM_And_W()
    {
        using var simulator = new OmronFINSSimulator();
        await simulator.StartUdpAsync(0);
        var port = simulator.UdpPort;

        var protocol = new OmronFINSProtocol();
        (await protocol.ConnectUdpAsync("127.0.0.1", port)).Should().BeTrue();
        try
        {
            var dmAddress = new PLCAddress("DM", 200, 1);
            var dmValue = BitConverter.GetBytes((short)12345);
            (await protocol.WriteAsync(dmAddress, dmValue)).Should().BeTrue();
            var dmRead = await protocol.ReadAsync(dmAddress);
            dmRead.Should().NotBeNull();
            dmRead!.Data.Should().BeEquivalentTo(dmValue);

            var wAddress = new PLCAddress("W", 100, 1);
            var wValue = BitConverter.GetBytes((short)6789);
            (await protocol.WriteAsync(wAddress, wValue)).Should().BeTrue();
            var wRead = await protocol.ReadAsync(wAddress);
            wRead.Should().NotBeNull();
            wRead!.Data.Should().BeEquivalentTo(wValue);
        }
        finally
        {
            await protocol.DisconnectAsync();
        }
    }

    #endregion

    #region 追加ケース（同時接続 / 再接続 / エラーコード / タイムアウト）

    [Fact]
    public async Task McBinary_Tcp_Should_Handle_Multiple_Concurrent_Clients()
    {
        using var simulator = new MitsubishiMCSimulator(MitsubishiPLCSeries.QJ71E71_Binary_Station1);
        await simulator.StartAsync(0);
        var port = simulator.TcpPort;

        var tasks = new List<Task>();
        try
        {
            for (var i = 0; i < 3; i++)
            {
                var index = i;
                tasks.Add(Task.Run(async () =>
                {
                    var protocol = new MitsubishiMCProtocol(MitsubishiPLCSeries.QJ71E71_Binary_Station1);
                    (await protocol.ConnectAsync("127.0.0.1", port)).Should().BeTrue();
                    try
                    {
                        var address = new PLCAddress("D", 300 + index, 1);
                        var value = BitConverter.GetBytes((short)(1000 + index));
                        (await protocol.WriteAsync(address, value)).Should().BeTrue();
                        var read = await protocol.ReadAsync(address);
                        read.Should().NotBeNull();
                        read!.Data.Should().BeEquivalentTo(value);
                    }
                    finally
                    {
                        await protocol.DisconnectAsync();
                    }
                }));
            }

            await Task.WhenAll(tasks);
            simulator.IsRunning.Should().BeTrue("全クライアント完了後もシミュレータは稼働しているべき");
        }
        finally
        {
            await simulator.StopAsync();
        }
    }

    [Fact]
    public async Task McBinary_Tcp_Should_Reconnect_After_Disconnect()
    {
        using var simulator = new MitsubishiMCSimulator(MitsubishiPLCSeries.QJ71E71_Binary_Station1);
        await simulator.StartAsync(0);
        var port = simulator.TcpPort;

        var protocol = new MitsubishiMCProtocol(MitsubishiPLCSeries.QJ71E71_Binary_Station1);
        try
        {
            (await protocol.ConnectAsync("127.0.0.1", port)).Should().BeTrue();
            (await protocol.WriteAsync(new PLCAddress("D", 500, 1), BitConverter.GetBytes((short)111))).Should().BeTrue();
            await protocol.DisconnectAsync();

            // 再接続後もシミュレータのメモリは保持されている
            (await protocol.ConnectAsync("127.0.0.1", port)).Should().BeTrue();
            var read = await protocol.ReadAsync(new PLCAddress("D", 500, 1));
            read.Should().NotBeNull();
            read!.Data.Should().BeEquivalentTo(BitConverter.GetBytes((short)111));
        }
        finally
        {
            await protocol.DisconnectAsync();
        }
    }

    [Fact]
    public async Task McBinary_Tcp_Should_Surface_Plc_ErrorCode_On_Invalid_Request()
    {
        // 読み出し要求に対し PLC エラーコード（0xC059: データ長異常）を返す偽サーバー (#26 追加ケース)。
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;

        var serverTask = Task.Run(async () =>
        {
            using var server = await listener.AcceptTcpClientAsync();
            using var serverStream = server.GetStream();
            var buf = new byte[1024];
            await serverStream.ReadAsync(buf); // 要求を読み捨てる
            var errorResponse = BuildBinaryErrorResponse(0xC059);
            await serverStream.WriteAsync(errorResponse);
        });

        var protocol = new MitsubishiMCProtocol(MitsubishiPLCSeries.QJ71E71_Binary_Station1);
        (await protocol.ConnectAsync("127.0.0.1", port)).Should().BeTrue();
        try
        {
            var result = await protocol.ReadWithResultAsync(new PLCAddress("D", 100, 1));

            result.Success.Should().BeFalse();
            result.ErrorCode.Should().Be(0xC059);
            result.ErrorMessage.Should().Be("データ長異常");
        }
        finally
        {
            await protocol.DisconnectAsync();
            await serverTask;
            listener.Stop();
        }
    }

    [Fact]
    public async Task McBinary_Tcp_Should_TimeOut_When_Server_Silent()
    {
        // 接続は受け付けるが応答を返さない偽サーバーに対し、RequestTimeout 以内に null を返すことを検証 (#26 追加ケース)。
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;

        var serverTask = Task.Run(async () =>
        {
            using var server = await listener.AcceptTcpClientAsync();
            using var serverStream = server.GetStream();
            var buf = new byte[1024];
            await serverStream.ReadAsync(buf); // 要求を読み取るが応答は返さない
            await Task.Delay(1000);
        });

        var protocol = new MitsubishiMCProtocol(MitsubishiPLCSeries.QJ71E71_Binary_Station1)
        {
            RequestTimeout = TimeSpan.FromMilliseconds(500)
        };
        (await protocol.ConnectAsync("127.0.0.1", port)).Should().BeTrue();
        try
        {
            var stopwatch = System.Diagnostics.Stopwatch.StartNew();
            var result = await protocol.ReadAsync(new PLCAddress("D", 100, 1));
            stopwatch.Stop();

            result.Should().BeNull("サーバー無応答時はタイムアウトして null を返すはず");
            stopwatch.Elapsed.Should().BeLessThan(TimeSpan.FromSeconds(3), "RequestTimeout 以内に制御が戻るはず");
        }
        finally
        {
            await protocol.DisconnectAsync();
            await serverTask;
            listener.Stop();
        }
    }

    #endregion

    #region ヘルパー

    private static byte[] BuildBinaryErrorResponse(ushort errorCode)
    {
        var frame = new List<byte>();
        frame.AddRange(Encoding.ASCII.GetBytes("D000")); // サブヘッダ
        frame.Add(0x00); // 応答元ネットワーク番号
        frame.Add(0xFF); // 応答元局番号
        frame.AddRange(BitConverter.GetBytes((ushort)0x03FF)); // 応答元ユニットI/O番号
        frame.Add(0x00); // 応答元マルチドロップ局番号
        frame.AddRange(BitConverter.GetBytes((ushort)2)); // 応答データ長（エラーコードのみ）
        frame.AddRange(BitConverter.GetBytes(errorCode)); // エラーコード
        return frame.ToArray();
    }

    #endregion
}
