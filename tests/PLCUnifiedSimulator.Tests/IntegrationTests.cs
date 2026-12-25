using System.Net.Sockets;
using System.Text;
using FluentAssertions;
using Microsoft.Extensions.Logging;
using Moq;
using PLCUnifiedSimulator.Core;
using PLCUnifiedSimulator.Protocols.Mitsubishi;
using PLCUnifiedSimulator.Protocols.Omron;
using PLCUnifiedSimulator.Simulators;
using Xunit;

namespace PLCUnifiedSimulator.Tests;

/// <summary>
/// 統合テスト - 実際の通信を含むテスト
/// </summary>
public class IntegrationTests : TestBase
{
    [Fact]
    public async Task MitsubishiMCProtocol_Should_Read_Write_Device_Values_Over_UDP()
    {
        // Arrange
        using var simulator = new MitsubishiMCSimulator();
        await simulator.StartUdpAsync(9000);

        var protocol = new MitsubishiMCProtocol();
        var connectResult = await protocol.ConnectUdpAsync("127.0.0.1", 9000);
        connectResult.Should().BeTrue();

        var address = new PLCAddress("D", 200, 1);
        var testValue = BitConverter.GetBytes((short)9999);

        try
        {
            // Act - 値を書き込み
            var writeResult = await protocol.WriteAsync(address, testValue);
            writeResult.Should().BeTrue();

            // 少し待機
            await Task.Delay(100);

            // Act - 値を読み取り
            var readResult = await protocol.ReadAsync(address);
            readResult.Should().NotBeNull();
            readResult!.Data.Should().BeEquivalentTo(testValue);
        }
        finally
        {
            await protocol.DisconnectAsync();
            await simulator.StopAsync();
        }
    }

    [Fact]
    public async Task OmronFINSProtocol_Should_Read_Write_Device_Values_Over_UDP()
    {
        // Arrange
        using var simulator = new OmronFINSSimulator();
        await simulator.StartUdpAsync(9001);

        var protocol = new OmronFINSProtocol();
        var connectResult = await protocol.ConnectUdpAsync("127.0.0.1", 9001);
        connectResult.Should().BeTrue();

        var address = new PLCAddress("DM", 200, 1);
        var testValue = BitConverter.GetBytes((short)7777);

        try
        {
            // Act - 値を書き込み
            var writeResult = await protocol.WriteAsync(address, testValue);
            writeResult.Should().BeTrue();

            // 少し待機
            await Task.Delay(100);

            // Act - 値を読み取り
            var readResult = await protocol.ReadAsync(address);
            readResult.Should().NotBeNull();
            readResult!.Data.Should().BeEquivalentTo(testValue);
        }
        finally
        {
            await protocol.DisconnectAsync();
            await simulator.StopAsync();
        }
    }

    [Fact]
    public async Task OmronFINSProtocol_Should_Connect_And_Read_Write_Over_TCP()
    {
        // Arrange - FINS/TCP 接続確立と DM の読み書き往復を検証 (#19 の回帰テスト)
        using var simulator = new OmronFINSSimulator();
        await simulator.StartAsync(9070);

        var protocol = new OmronFINSProtocol();
        var connectResult = await protocol.ConnectAsync("127.0.0.1", 9070);
        connectResult.Should().BeTrue("FINS/TCP の接続確立が成功するはず");

        var address = new PLCAddress("DM", 300, 1);
        var testValue = BitConverter.GetBytes((short)4321);

        try
        {
            // Act - 値を書き込み
            var writeResult = await protocol.WriteAsync(address, testValue);
            writeResult.Should().BeTrue("FINS/TCP での書き込みが成功するはず");

            // Act - 値を読み取り
            var readResult = await protocol.ReadAsync(address);
            readResult.Should().NotBeNull("FINS/TCP での読み取りが成功するはず");
            readResult!.Data.Should().BeEquivalentTo(testValue);
        }
        finally
        {
            await protocol.DisconnectAsync();
            await simulator.StopAsync();
        }
    }

    [Fact]
    public async Task MitsubishiMCSimulator_Should_Handle_Multiple_UDP_Clients_Concurrently()
    {
        // Arrange
        using var simulator = new MitsubishiMCSimulator();
        await simulator.StartUdpAsync(9002);

        var tasks = new List<Task>();

        try
        {
            // Act - 複数のクライアントが同時にアクセス
            for (int i = 0; i < 3; i++) // クライアント数を減らして安定させる
            {
                var clientTask = Task.Run(async () =>
                {
                    var protocol = new MitsubishiMCProtocol();
                    var connectResult = await protocol.ConnectUdpAsync("127.0.0.1", 9002);
                    if (connectResult)
                    {
                        try
                        {
                            var address = new PLCAddress("D", 300 + i, 1);
                            var testValue = BitConverter.GetBytes((short)(1000 + i));

                            // 書き込み
                            var writeResult = await protocol.WriteAsync(address, testValue);
                            if (writeResult)
                            {
                                await Task.Delay(50);

                                // 読み取り
                                var readResult = await protocol.ReadAsync(address);
                                readResult.Should().NotBeNull();
                                readResult!.Data.Should().BeEquivalentTo(testValue);
                            }
                        }
                        finally
                        {
                            await protocol.DisconnectAsync();
                        }
                    }
                });

                tasks.Add(clientTask);
            }

            // Assert - すべてのクライアントが正常に完了
            await Task.WhenAll(tasks);
            simulator.IsRunning.Should().BeTrue();
        }
        finally
        {
            await simulator.StopAsync();
        }
    }

    [Fact]
    public async Task Simulator_Should_Persist_Device_Values_Across_Multiple_Operations()
    {
        // Arrange
        using var simulator = new MitsubishiMCSimulator();
        await simulator.StartUdpAsync(9003);

        var protocol = new MitsubishiMCProtocol();
        var connectResult = await protocol.ConnectUdpAsync("127.0.0.1", 9003);
        connectResult.Should().BeTrue();

        try
        {
            // Act - 複数のアドレスに値を設定
            var addresses = new[]
            {
                new PLCAddress("D", 400, 1),
                new PLCAddress("M", 400, 1),
                new PLCAddress("X", 400, 1)
            };
            var values = new[]
            {
                BitConverter.GetBytes((short)1111),
                new byte[] { 0x01, 0x00 },
                new byte[] { 0x01, 0x00 }
            };

            // 値を書き込み
            for (int i = 0; i < addresses.Length; i++)
            {
                var writeResult = await protocol.WriteAsync(addresses[i], values[i]);
                writeResult.Should().BeTrue();
            }

            await Task.Delay(100);

            // 値を読み取り直し
            for (int i = 0; i < addresses.Length; i++)
            {
                var readResult = await protocol.ReadAsync(addresses[i]);
                readResult.Should().NotBeNull();
                readResult!.Data.Should().BeEquivalentTo(values[i]);
            }

            // Assert - シミュレータの内部状態も確認
            foreach (var address in addresses)
            {
                var simulatorValue = simulator.GetDeviceValue(address);
                simulatorValue.Should().NotBeNull();
            }
        }
        finally
        {
            await protocol.DisconnectAsync();
            await simulator.StopAsync();
        }
    }

    [Fact]
    public async Task Protocol_Should_Handle_Disconnection_And_Reconnection()
    {
        // Arrange
        using var simulator = new MitsubishiMCSimulator();
        await simulator.StartUdpAsync(9004);

        var protocol = new MitsubishiMCProtocol();

        try
        {
            // Act - 接続
            var connectResult = await protocol.ConnectUdpAsync("127.0.0.1", 9004);
            connectResult.Should().BeTrue();
            protocol.IsConnected.Should().BeTrue();

            // 切断
            await protocol.DisconnectAsync();
            protocol.IsConnected.Should().BeFalse();

            // 再接続
            var reconnectResult = await protocol.ConnectUdpAsync("127.0.0.1", 9004);
            reconnectResult.Should().BeTrue();
            protocol.IsConnected.Should().BeTrue();

            // 再接続後に操作可能
            var address = new PLCAddress("D", 500, 1);
            var testValue = BitConverter.GetBytes((short)5555);
            var writeResult = await protocol.WriteAsync(address, testValue);
            writeResult.Should().BeTrue();
        }
        finally
        {
            await protocol.DisconnectAsync();
            await simulator.StopAsync();
        }
    }

    [Fact]
    public async Task Simulator_Should_Handle_Device_Value_Type_Conversions()
    {
        // Arrange
        using var simulator = new MitsubishiMCSimulator();
        await simulator.StartUdpAsync(9005);

        var protocol = new MitsubishiMCProtocol();
        var connectResult = await protocol.ConnectUdpAsync("127.0.0.1", 9005);
        connectResult.Should().BeTrue();

        try
        {
            // Act - さまざまなデータ型の書き込みと読み取り
            var testCases = new[]
            {
                (new PLCAddress("D", 600, 1), BitConverter.GetBytes((short)1234)),
                (new PLCAddress("D", 601, 2), BitConverter.GetBytes(12345678)),
                (new PLCAddress("M", 600, 1), new byte[] { 0x01, 0x00 })
            };

            foreach (var (address, value) in testCases)
            {
                // 書き込み
                var writeResult = await protocol.WriteAsync(address, value);
                writeResult.Should().BeTrue();

                await Task.Delay(50);

                // 読み取り
                var readResult = await protocol.ReadAsync(address);
                readResult.Should().NotBeNull();
                readResult!.Data.Should().BeEquivalentTo(value);
            }
        }
        finally
        {
            await protocol.DisconnectAsync();
            await simulator.StopAsync();
        }
    }

    [Fact]
    public async Task MitsubishiMCSimulator_Should_Reassemble_Split_TCP_Request()
    {
        // Arrange - 1 フレームを複数パケットに分割して送っても正しく処理されることを検証 (#24)
        using var simulator = new MitsubishiMCSimulator();
        await simulator.StartAsync(9071);

        var deviceCode = MitsubishiPLCSeriesInfo.GetSeriesInfo(MitsubishiPLCSeries.QJ71E71_Binary_Station1).SupportedDevices["D"].Code;
        var testValue = BitConverter.GetBytes((short)1234);

        using var client = new TcpClient();
        await client.ConnectAsync("127.0.0.1", 9071);
        var stream = client.GetStream();

        // Act - 書き込み要求を 2 パケットに分割して送信
        var writeRequest = BuildBinaryWriteRequest(deviceCode, 100, testValue);
        await stream.WriteAsync(writeRequest.AsMemory(0, 11));
        await Task.Delay(50);
        await stream.WriteAsync(writeRequest.AsMemory(11));

        var writeResponse = await ReadMcFrameFromStreamAsync(stream);
        writeResponse.Should().NotBeNull("分割された書き込み要求が再構成されて処理されるはず");
        IsMcSuccess(writeResponse!).Should().BeTrue("書き込み応答は正常であるはず");

        // Act - 読み取り要求を 3 パケットに分割して送信
        var readRequest = BuildBinaryReadRequest(deviceCode, 100, 1);
        await stream.WriteAsync(readRequest.AsMemory(0, 5));
        await Task.Delay(50);
        await stream.WriteAsync(readRequest.AsMemory(5, 8));
        await Task.Delay(50);
        await stream.WriteAsync(readRequest.AsMemory(13));

        var readResponse = await ReadMcFrameFromStreamAsync(stream);
        readResponse.Should().NotBeNull("分割された読み取り要求が再構成されて処理されるはず");
        IsMcSuccess(readResponse!).Should().BeTrue("読み取り応答は正常であるはず");

        // Assert - 分割送信した書き込みの値が正しく読み取れる
        ExtractMcData(readResponse!).Should().BeEquivalentTo(testValue);

        await simulator.StopAsync();
    }

    [Fact]
    public async Task MitsubishiMCProtocol_Should_Reassemble_Split_TCP_Response()
    {
        // Arrange - 応答が分割されて届いてもクライアント側で正しく組み立てられることを検証 (#24)
        var listener = new TcpListener(System.Net.IPAddress.Loopback, 9072);
        listener.Start();

        var serverTask = Task.Run(async () =>
        {
            using var server = await listener.AcceptTcpClientAsync();
            using var serverStream = server.GetStream();
            // クライアントの読み取り要求（21 バイト）を受信
            await ReadBytesExactlyAsync(serverStream, 21);
            // 正常応答を 2 パケットに分割して送信
            var response = BuildBinarySuccessResponse(new byte[] { 0x34, 0x12 });
            await serverStream.WriteAsync(response.AsMemory(0, 8));
            await Task.Delay(50);
            await serverStream.WriteAsync(response.AsMemory(8));
        });

        var protocol = new MitsubishiMCProtocol();
        var connectResult = await protocol.ConnectAsync("127.0.0.1", 9072);
        connectResult.Should().BeTrue();

        try
        {
            // Act
            var readResult = await protocol.ReadAsync(new PLCAddress("D", 100, 1));

            // Assert - 分割された応答が正しく組み立てられている
            readResult.Should().NotBeNull("分割された応答が再構成されて処理されるはず");
            readResult!.Data.Should().BeEquivalentTo(new byte[] { 0x34, 0x12 });
        }
        finally
        {
            await protocol.DisconnectAsync();
            await serverTask;
            listener.Stop();
        }
    }

    [Fact]
    public async Task MitsubishiMCProtocol_UDP_ReadAsync_Should_Timeout_When_No_Response()
    {
        // Arrange - 応答を返さない UDP サーバーに対し、RequestTimeout 以内に制御が返ることを検証 (#23)
        using var sink = new UdpClient(9073); // 受信するが応答しないサーバーの代わり
        var protocol = new MitsubishiMCProtocol { RequestTimeout = TimeSpan.FromMilliseconds(500) };
        var connectResult = await protocol.ConnectUdpAsync("127.0.0.1", 9073);
        connectResult.Should().BeTrue();

        try
        {
            // Act
            var stopwatch = System.Diagnostics.Stopwatch.StartNew();
            var result = await protocol.ReadAsync(new PLCAddress("D", 100, 1));
            stopwatch.Stop();

            // Assert - タイムアウトして null が返り、指定時間内に制御が戻る
            result.Should().BeNull("応答が無い場合はタイムアウトして null を返すはず");
            stopwatch.Elapsed.Should().BeLessThan(TimeSpan.FromSeconds(3), "RequestTimeout 以内に制御が戻るはず");
        }
        finally
        {
            await protocol.DisconnectAsync();
        }
    }

    [Fact]
    public async Task MitsubishiMCProtocol_UDP_ReadAsync_Should_Honor_CancellationToken()
    {
        // Arrange - CancellationToken で UDP 受信を中断できることを検証 (#23)
        using var sink = new UdpClient(9074);
        var protocol = new MitsubishiMCProtocol { RequestTimeout = TimeSpan.FromSeconds(30) }; // タイムアウトに頼らずキャンセルで終端
        var connectResult = await protocol.ConnectUdpAsync("127.0.0.1", 9074);
        connectResult.Should().BeTrue();

        using var cts = new CancellationTokenSource(100);

        try
        {
            // Act
            var stopwatch = System.Diagnostics.Stopwatch.StartNew();
            var result = await protocol.ReadAsync(new PLCAddress("D", 100, 1), cts.Token);
            stopwatch.Stop();

            // Assert - キャンセルにより速やかに制御が戻る
            result.Should().BeNull("キャンセル後は null を返すはず");
            stopwatch.Elapsed.Should().BeLessThan(TimeSpan.FromSeconds(3), "キャンセルにより速やかに制御が戻るはず");
        }
        finally
        {
            await protocol.DisconnectAsync();
        }
    }

    [Fact]
    public async Task MitsubishiMCProtocol_TCP_ReadAsync_Should_Timeout_When_Server_Silent()
    {
        // Arrange - 接続はするが応答を返さない TCP サーバーに対し、RequestTimeout 以内に制御が返ることを検証 (#23)
        var listener = new TcpListener(System.Net.IPAddress.Loopback, 9075);
        listener.Start();

        var serverTask = Task.Run(async () =>
        {
            using var server = await listener.AcceptTcpClientAsync();
            using var serverStream = server.GetStream();
            // 要求を読み取るが応答は返さない（接続は生かしたまま）
            var buf = new byte[1024];
            await serverStream.ReadAsync(buf);
            await Task.Delay(1000);
        });

        var protocol = new MitsubishiMCProtocol { RequestTimeout = TimeSpan.FromMilliseconds(500) };
        var connectResult = await protocol.ConnectAsync("127.0.0.1", 9075);
        connectResult.Should().BeTrue();

        try
        {
            // Act
            var stopwatch = System.Diagnostics.Stopwatch.StartNew();
            var result = await protocol.ReadAsync(new PLCAddress("D", 100, 1));
            stopwatch.Stop();

            // Assert
            result.Should().BeNull("応答が無い場合はタイムアウトして null を返すはず");
            stopwatch.Elapsed.Should().BeLessThan(TimeSpan.FromSeconds(3), "RequestTimeout 以内に制御が戻るはず");
        }
        finally
        {
            await protocol.DisconnectAsync();
            await serverTask;
            listener.Stop();
        }
    }

    [Fact]
    public async Task MitsubishiMCProtocol_ReadWithResultAsync_Should_Surface_Plc_ErrorCode()
    {
        // Arrange - PLC がエラーコードを返す応答に対し、クライアント API がそれを取得できることを検証 (#22)
        var listener = new TcpListener(System.Net.IPAddress.Loopback, 9076);
        listener.Start();

        var serverTask = Task.Run(async () =>
        {
            using var server = await listener.AcceptTcpClientAsync();
            using var serverStream = server.GetStream();
            await ReadBytesExactlyAsync(serverStream, 21); // クライアントの要求を受信
            var response = BuildBinaryErrorResponse(0xC059); // データ長異常
            await serverStream.WriteAsync(response);
        });

        var protocol = new MitsubishiMCProtocol();
        var connectResult = await protocol.ConnectAsync("127.0.0.1", 9076);
        connectResult.Should().BeTrue();

        try
        {
            // Act
            var result = await protocol.ReadWithResultAsync(new PLCAddress("D", 100, 1));

            // Assert - PLC が返したエラーコードと呼び出し側が取得できる
            result.Success.Should().BeFalse("PLC がエラーを返したため失敗するはず");
            result.ErrorCode.Should().Be(0xC059, "シミュレータが返したデータ長異常のコードが取得できるはず");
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
    public async Task MitsubishiMCProtocol_ReadWithResultAsync_Should_Return_Success_With_Data()
    {
        // Arrange - 正常往復では Success=true / ErrorCode=0 / データが返ることを検証 (#22)
        using var simulator = new MitsubishiMCSimulator();
        await simulator.StartUdpAsync(9077);

        var protocol = new MitsubishiMCProtocol();
        var connectResult = await protocol.ConnectUdpAsync("127.0.0.1", 9077);
        connectResult.Should().BeTrue();

        var address = new PLCAddress("D", 400, 1);
        var testValue = BitConverter.GetBytes((short)5678);

        try
        {
            // Act
            var writeResult = await protocol.WriteWithResultAsync(address, testValue);
            await Task.Delay(50);
            var readResult = await protocol.ReadWithResultAsync(address);

            // Assert
            writeResult.Success.Should().BeTrue();
            writeResult.ErrorCode.Should().Be(0);
            readResult.Success.Should().BeTrue();
            readResult.ErrorCode.Should().Be(0);
            readResult.Data.Should().BeEquivalentTo(testValue);
        }
        finally
        {
            await protocol.DisconnectAsync();
            await simulator.StopAsync();
        }
    }

    [Fact]
    public void PLCErrorCode_Should_Map_Known_Error_Codes()
    {
        // 主要エラーコードの日本語メッセージ対応表を検証 (#22)
        PLCErrorCode.GetMessage(0x0000).Should().Be("正常");
        PLCErrorCode.GetMessage(0xC058).Should().Be("指定デバイスなし");
        PLCErrorCode.GetMessage(0xC059).Should().Be("データ長異常");
        PLCErrorCode.GetMessage(0xC05C).Should().Be("コマンド異常");
        PLCErrorCode.GetMessage(0xC050).Should().Be("フレーム異常");
        PLCErrorCode.GetMessage(0xC070).Should().Be("その他エラー");
        PLCErrorCode.GetMessage(0xABCD).Should().Be("エラーコード 0xABCD", "既知外のコードは 16 進表記で返す");
    }

    [Fact]
    public async Task MitsubishiMCProtocol_BitDevice_Should_Set_Bit_Without_Affecting_Neighbors()
    {
        // Arrange - M10 を ON にしても M11 は OFF のまま、ビット独立性を検証 (#21)
        using var simulator = new MitsubishiMCSimulator();
        await simulator.StartUdpAsync(9078);

        var protocol = new MitsubishiMCProtocol();
        var connectResult = await protocol.ConnectUdpAsync("127.0.0.1", 9078);
        connectResult.Should().BeTrue();

        try
        {
            // Act - M10 のみ ON
            (await protocol.WriteAsync(new PLCAddress("M", 10, 1), new byte[] { 0x01, 0x00 })).Should().BeTrue();
            await Task.Delay(50);

            // Assert - M10=ON / M11=OFF（read-modify-write により近傍ビットを保持）
            var m10 = await protocol.ReadAsync(new PLCAddress("M", 10, 1));
            var m11 = await protocol.ReadAsync(new PLCAddress("M", 11, 1));
            m10.Should().NotBeNull();
            m11.Should().NotBeNull();
            ((m10!.Data[0] & 0x01) != 0).Should().BeTrue("M10 は ON のはず");
            ((m11!.Data[0] & 0x01) != 0).Should().BeFalse("M11 は OFF のままのはず");

            // Act - M11 を ON（M10 を保持すべき）
            (await protocol.WriteAsync(new PLCAddress("M", 11, 1), new byte[] { 0x01, 0x00 })).Should().BeTrue();
            await Task.Delay(50);

            // Assert - M10=ON 維持 / M11=ON
            var m10After = await protocol.ReadAsync(new PLCAddress("M", 10, 1));
            var m11After = await protocol.ReadAsync(new PLCAddress("M", 11, 1));
            ((m10After!.Data[0] & 0x01) != 0).Should().BeTrue("M10 は ON を維持するはず");
            ((m11After!.Data[0] & 0x01) != 0).Should().BeTrue("M11 は ON になるはず");
        }
        finally
        {
            await protocol.DisconnectAsync();
            await simulator.StopAsync();
        }
    }

    [Fact]
    public async Task MitsubishiMCProtocol_Should_Use_Bit_Access_Subcommand_For_Bit_Device()
    {
        // Arrange - ビットデバイス(M)はサブコマンド 0x0001、ワード(D)は 0x0000 を使うことを検証 (#21)
        var listener = new TcpListener(System.Net.IPAddress.Loopback, 9079);
        listener.Start();
        var capturedSubCommands = new List<ushort>();

        var serverTask = Task.Run(async () =>
        {
            using var server = await listener.AcceptTcpClientAsync();
            using var serverStream = server.GetStream();
            for (int k = 0; k < 2; k++)
            {
                var req = await ReadBytesExactlyAsync(serverStream, 21);
                if (req == null)
                {
                    break;
                }
                capturedSubCommands.Add(BitConverter.ToUInt16(req, 13));
                var resp = BuildBinarySuccessResponse(Array.Empty<byte>());
                await serverStream.WriteAsync(resp);
            }
        });

        var protocol = new MitsubishiMCProtocol();
        var connectResult = await protocol.ConnectAsync("127.0.0.1", 9079);
        connectResult.Should().BeTrue();

        try
        {
            await protocol.ReadAsync(new PLCAddress("M", 100, 1)); // ビットデバイス
            await protocol.ReadAsync(new PLCAddress("D", 100, 1)); // ワードデバイス
            await Task.Delay(100);

            capturedSubCommands.Should().HaveCount(2);
            capturedSubCommands[0].Should().Be(0x0001, "ビットデバイスは 16ビット単位アクセス(0x0001)を使うはず");
            capturedSubCommands[1].Should().Be(0x0000, "ワードデバイスはワード単位アクセス(0x0000)を使うはず");
        }
        finally
        {
            await protocol.DisconnectAsync();
            await serverTask;
            listener.Stop();
        }
    }

    [Fact]
    public async Task MitsubishiMCProtocol_BitDevice_Should_RoundTrip_NonAligned_Bit()
    {
        // Arrange - ワード境界に揃わないビット(M600)でも値が正しく往復することを検証 (#21)
        using var simulator = new MitsubishiMCSimulator();
        await simulator.StartUdpAsync(9080);

        var protocol = new MitsubishiMCProtocol();
        var connectResult = await protocol.ConnectUdpAsync("127.0.0.1", 9080);
        connectResult.Should().BeTrue();

        var address = new PLCAddress("M", 600, 1); // 600 % 16 = 8（ワード内オフセット 8）

        try
        {
            (await protocol.WriteAsync(address, new byte[] { 0x01, 0x00 })).Should().BeTrue();
            await Task.Delay(50);

            var read = await protocol.ReadAsync(address);
            read.Should().NotBeNull();
            ((read!.Data[0] & 0x01) != 0).Should().BeTrue("M600 は ON のはず");

            // 同じワード内の他ビット(M599)は OFF のまま
            var neighbor = await protocol.ReadAsync(new PLCAddress("M", 599, 1));
            ((neighbor!.Data[0] & 0x01) != 0).Should().BeFalse("M599 は OFF のままのはず");
        }
        finally
        {
            await protocol.DisconnectAsync();
            await simulator.StopAsync();
        }
    }

    [Fact]
    public async Task MitsubishiMCProtocol_ASCII_Should_Read_Write_Word_Device_Over_UDP()
    {
        // Arrange - ASCII シリーズでワードデバイス(D)の読み書きが往復することを検証 (#20)
        using var simulator = new MitsubishiMCSimulator(MitsubishiPLCSeries.QJ71E71_ASCII_Station1);
        await simulator.StartUdpAsync(9081);

        var protocol = new MitsubishiMCProtocol(MitsubishiPLCSeries.QJ71E71_ASCII_Station1);
        var connectResult = await protocol.ConnectUdpAsync("127.0.0.1", 9081);
        connectResult.Should().BeTrue();

        var address = new PLCAddress("D", 200, 1);
        var testValue = BitConverter.GetBytes((short)9999);

        try
        {
            (await protocol.WriteAsync(address, testValue)).Should().BeTrue("ASCII での書き込みが成功するはず");
            await Task.Delay(50);

            var read = await protocol.ReadAsync(address);
            read.Should().NotBeNull("ASCII での読み取りが成功するはず");
            read!.Data.Should().BeEquivalentTo(testValue);
        }
        finally
        {
            await protocol.DisconnectAsync();
            await simulator.StopAsync();
        }
    }

    [Fact]
    public async Task MitsubishiMCProtocol_ASCII_Should_Set_Bit_Independently_Over_UDP()
    {
        // Arrange - ASCII シリーズでビットデバイス(M)の独立性が保たれることを検証 (#20/#21)
        using var simulator = new MitsubishiMCSimulator(MitsubishiPLCSeries.QJ71E71_ASCII_Station1);
        await simulator.StartUdpAsync(9082);

        var protocol = new MitsubishiMCProtocol(MitsubishiPLCSeries.QJ71E71_ASCII_Station1);
        var connectResult = await protocol.ConnectUdpAsync("127.0.0.1", 9082);
        connectResult.Should().BeTrue();

        try
        {
            (await protocol.WriteAsync(new PLCAddress("M", 10, 1), new byte[] { 0x01, 0x00 })).Should().BeTrue();
            await Task.Delay(50);

            var m10 = await protocol.ReadAsync(new PLCAddress("M", 10, 1));
            var m11 = await protocol.ReadAsync(new PLCAddress("M", 11, 1));
            m10.Should().NotBeNull();
            m11.Should().NotBeNull();
            ((m10!.Data[0] & 0x01) != 0).Should().BeTrue("M10 は ON のはず");
            ((m11!.Data[0] & 0x01) != 0).Should().BeFalse("M11 は OFF のままのはず");
        }
        finally
        {
            await protocol.DisconnectAsync();
            await simulator.StopAsync();
        }
    }

    [Theory]
    [InlineData(MitsubishiPLCSeries.QJ71E71_ASCII_Station1, 9083)]
    [InlineData(MitsubishiPLCSeries.QJ71E71_ASCII_Station2, 9084)]
    [InlineData(MitsubishiPLCSeries.QJ71E71_ASCII_Station3, 9085)]
    [InlineData(MitsubishiPLCSeries.FX5U_CPU_ASCII, 9086)]
    public async Task MitsubishiMCProtocol_ASCII_Should_RoundTrip_Across_All_Ascii_Series(MitsubishiPLCSeries series, int port)
    {
        // Arrange - 定義されている全 ASCII シリーズで D/M が往復し、対応機種一覧と実装が一致することを検証 (#20)
        using var simulator = new MitsubishiMCSimulator(series);
        await simulator.StartUdpAsync(port);

        var protocol = new MitsubishiMCProtocol(series);
        var connectResult = await protocol.ConnectUdpAsync("127.0.0.1", port);
        connectResult.Should().BeTrue();

        try
        {
            var dAddr = new PLCAddress("D", 500, 1);
            var dValue = BitConverter.GetBytes((short)4321);
            (await protocol.WriteAsync(dAddr, dValue)).Should().BeTrue();

            var mAddr = new PLCAddress("M", 300, 1);
            (await protocol.WriteAsync(mAddr, new byte[] { 0x01, 0x00 })).Should().BeTrue();

            await Task.Delay(50);

            var dRead = await protocol.ReadAsync(dAddr);
            dRead.Should().NotBeNull();
            dRead!.Data.Should().BeEquivalentTo(dValue);

            var mRead = await protocol.ReadAsync(mAddr);
            mRead.Should().NotBeNull();
            ((mRead!.Data[0] & 0x01) != 0).Should().BeTrue("M300 は ON のはず");
        }
        finally
        {
            await protocol.DisconnectAsync();
            await simulator.StopAsync();
        }
    }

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

    private static byte[] BuildBinaryReadRequest(byte deviceCode, int address, ushort count)
    {
        var frame = new List<byte>();
        frame.AddRange(Encoding.ASCII.GetBytes("5000")); // サブヘッダ
        frame.Add(0x00); // ネットワーク番号
        frame.Add(0xFF); // 局番号
        frame.AddRange(BitConverter.GetBytes((ushort)0x03FF)); // ユニットI/O番号
        frame.Add(0x00); // マルチドロップ局番号
        frame.AddRange(BitConverter.GetBytes((ushort)10)); // 要求データ長
        frame.AddRange(BitConverter.GetBytes((ushort)0x0401)); // バッチ読み出し
        frame.AddRange(BitConverter.GetBytes((ushort)0x0000)); // サブコマンド
        frame.AddRange(BitConverter.GetBytes(address).Take(3).ToArray()); // デバイス番号(3バイト)
        frame.Add(deviceCode); // デバイスコード
        frame.AddRange(BitConverter.GetBytes(count)); // 点数
        return frame.ToArray();
    }

    private static byte[] BuildBinaryWriteRequest(byte deviceCode, int address, byte[] data)
    {
        var frame = new List<byte>();
        frame.AddRange(Encoding.ASCII.GetBytes("5000")); // サブヘッダ
        frame.Add(0x00); // ネットワーク番号
        frame.Add(0xFF); // 局番号
        frame.AddRange(BitConverter.GetBytes((ushort)0x03FF)); // ユニットI/O番号
        frame.Add(0x00); // マルチドロップ局番号
        frame.AddRange(BitConverter.GetBytes((ushort)(10 + data.Length))); // 要求データ長
        frame.AddRange(BitConverter.GetBytes((ushort)0x1401)); // バッチ書き込み
        frame.AddRange(BitConverter.GetBytes((ushort)0x0000)); // サブコマンド
        frame.AddRange(BitConverter.GetBytes(address).Take(3).ToArray()); // デバイス番号(3バイト)
        frame.Add(deviceCode); // デバイスコード
        frame.AddRange(BitConverter.GetBytes((ushort)(data.Length / 2))); // 点数
        frame.AddRange(data); // データ
        return frame.ToArray();
    }

    private static byte[] BuildBinarySuccessResponse(byte[] data)
    {
        var frame = new List<byte>();
        frame.AddRange(Encoding.ASCII.GetBytes("D000")); // サブヘッダ
        frame.Add(0x00); // 応答元ネットワーク番号
        frame.Add(0xFF); // 応答元局番号
        frame.AddRange(BitConverter.GetBytes((ushort)0x03FF)); // 応答元ユニットI/O番号
        frame.Add(0x00); // 応答元マルチドロップ局番号
        frame.AddRange(BitConverter.GetBytes((ushort)(2 + data.Length))); // 応答データ長
        frame.AddRange(BitConverter.GetBytes((ushort)0x0000)); // エラーコード（正常）
        frame.AddRange(data); // データ
        return frame.ToArray();
    }

    private static async Task<byte[]?> ReadMcFrameFromStreamAsync(NetworkStream stream)
    {
        var header = await ReadBytesExactlyAsync(stream, 11);
        if (header == null)
        {
            return null;
        }

        var dataLength = BitConverter.ToUInt16(header, 9);
        var body = await ReadBytesExactlyAsync(stream, dataLength);
        if (body == null)
        {
            return null;
        }

        var frame = new byte[11 + dataLength];
        Array.Copy(header, 0, frame, 0, 11);
        Array.Copy(body, 0, frame, 11, dataLength);
        return frame;
    }

    private static async Task<byte[]?> ReadBytesExactlyAsync(NetworkStream stream, int count)
    {
        if (count == 0)
        {
            return Array.Empty<byte>();
        }

        var buffer = new byte[count];
        var offset = 0;
        while (offset < count)
        {
            var bytesRead = await stream.ReadAsync(buffer.AsMemory(offset, count - offset));
            if (bytesRead <= 0)
            {
                return null;
            }
            offset += bytesRead;
        }
        return buffer;
    }

    private static bool IsMcSuccess(byte[] frame)
    {
        if (frame.Length < 13)
        {
            return false;
        }

        if (Encoding.ASCII.GetString(frame, 0, 4) != "D000")
        {
            return false;
        }

        return BitConverter.ToUInt16(frame, 11) == 0;
    }

    private static byte[] ExtractMcData(byte[] frame)
    {
        const int dataStart = 13;
        if (frame.Length <= dataStart)
        {
            return Array.Empty<byte>();
        }

        var data = new byte[frame.Length - dataStart];
        Array.Copy(frame, dataStart, data, 0, data.Length);
        return data;
    }
}
