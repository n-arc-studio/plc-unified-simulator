using FluentAssertions;
using Opc.Ua;
using Opc.Ua.Client;
using PLCUnifiedSimulator.Core;
using PLCUnifiedSimulator.OpcUa;
using PLCUnifiedSimulator.Protocols.Mitsubishi;
using PLCUnifiedSimulator.Simulators;
using Xunit;

namespace PLCUnifiedSimulator.Tests.Integration;

/// <summary>
/// OPC UA サーバ (#47) の統合テスト。シミュレータを OPC UA ノードとして公開し、
/// OPC UA クライアント経由での読み書きがシミュレータのデバイスメモリと双方向で同期することを検証する。
/// </summary>
public class OpcUaRoundTripTests
{
    private static SimulatorDeviceSource CreateSource(IPLCSimulator simulator) =>
        new(
            "Mitsubishi",
            simulator,
            new[] { new DeviceDescriptor("D", true), new DeviceDescriptor("M", false) },
            Range: 5);

    private static async Task<ApplicationConfiguration> CreateClientConfigurationAsync()
    {
        var pkiRoot = Path.Combine(Path.GetTempPath(), "plc-unified-simulator-opcua-test-pki", Guid.NewGuid().ToString("N"));
        var configuration = new ApplicationConfiguration
        {
            ApplicationName = "PLCUnifiedSimulatorTestClient",
            ApplicationUri = "urn:plc-unified-simulator:test-client",
            ProductUri = "https://github.com/n-arc-studio/plc-unified-simulator",
            ApplicationType = ApplicationType.Client,
            SecurityConfiguration = new SecurityConfiguration
            {
                ApplicationCertificate = new CertificateIdentifier
                {
                    StoreType = CertificateStoreType.Directory,
                    StorePath = Path.Combine(pkiRoot, "own"),
                    SubjectName = "CN=PLCUnifiedSimulatorTestClient, O=PLC Unified Simulator, C=JP",
                },
                TrustedIssuerCertificates = new CertificateTrustList
                {
                    StoreType = CertificateStoreType.Directory,
                    StorePath = Path.Combine(pkiRoot, "issuer"),
                },
                TrustedPeerCertificates = new CertificateTrustList
                {
                    StoreType = CertificateStoreType.Directory,
                    StorePath = Path.Combine(pkiRoot, "trusted"),
                },
                RejectedCertificateStore = new CertificateTrustList
                {
                    StoreType = CertificateStoreType.Directory,
                    StorePath = Path.Combine(pkiRoot, "rejected"),
                },
                AutoAcceptUntrustedCertificates = true,
                RejectSHA1SignedCertificates = true,
                MinimumCertificateKeySize = 2048,
            },
            TransportQuotas = new TransportQuotas { OperationTimeout = 15000 },
            ClientConfiguration = new ClientConfiguration { DefaultSessionTimeout = 60000 },
        };
        await configuration.ValidateAsync(ApplicationType.Client);
        return configuration;
    }

    private static async Task<Session> ConnectAsync(ApplicationConfiguration configuration, string endpointUrl)
    {
        var endpoint = CoreClientUtils.SelectEndpoint(configuration, endpointUrl, false, 15000);
        var configuredEndpoint = new ConfiguredEndpoint(null, endpoint, EndpointConfiguration.Create(configuration));
        var identity = new UserIdentity(new AnonymousIdentityToken());
        return await Session.Create(
            configuration,
            configuredEndpoint,
            updateBeforeConnect: false,
            sessionName: "plc-unified-simulator-test",
            sessionTimeout: 60000,
            identity: identity,
            preferredLocales: null,
            ct: CancellationToken.None);
    }

    private static object? ReadValue(Session session, NodeId nodeId)
    {
        var nodesToRead = new ReadValueIdCollection
        {
            new ReadValueId { NodeId = nodeId, AttributeId = Attributes.Value },
        };
        session.Read(null, 0, TimestampsToReturn.Both, nodesToRead, out var results, out _);
        results[0].StatusCode.Code.Should().Be((uint)StatusCodes.Good);
        return results[0].Value;
    }

    private static void WriteValue(Session session, NodeId nodeId, object value)
    {
        var nodesToWrite = new WriteValueCollection
        {
            new WriteValue { NodeId = nodeId, AttributeId = Attributes.Value, Value = new DataValue { Value = value } },
        };
        session.Write(null, nodesToWrite, out var results, out _);
        results[0].Code.Should().Be((uint)StatusCodes.Good);
    }

    [Fact]
    public async Task Server_ExposesWordDevice_AndSynchronizesBidirectionally()
    {
        var simulator = new MitsubishiMCSimulator(MitsubishiPLCSeries.QJ71E71_Binary_Station1);
        await simulator.StartAsync(0);
        var host = new OpcUaServerHost(new[] { CreateSource(simulator) });
        var configuration = await CreateClientConfigurationAsync();
        Session? session = null;
        try
        {
            await host.StartAsync();
            session = await ConnectAsync(configuration, host.EndpointUrl);

            var nsIndex = session.NamespaceUris.GetIndex(DeviceNodeManager.NamespaceUri);
            nsIndex.Should().BeGreaterThan(0, "デバイス名前空間が登録されているべき");
            var d0 = new NodeId("D0", (ushort)nsIndex);

            // 初期値は 0。
            ReadValue(session, d0).Should().Be((ushort)0);

            // OPC UA 経由の書き込み -> シミュレータのデバイスメモリへ反映。
            WriteValue(session, d0, (ushort)1234);
            var raw = simulator.GetDeviceValue(new PLCAddress("D", 0, 1));
            raw.Should().NotBeNull();
            BitConverter.ToUInt16(raw!, 0).Should().Be(1234);

            // シミュレータへの書き込み -> OPC UA 読み取りへ反映。
            simulator.SetDeviceValue(new PLCAddress("D", 1, 1), BitConverter.GetBytes((ushort)9999));
            ReadValue(session, new NodeId("D1", (ushort)nsIndex)).Should().Be((ushort)9999);
        }
        finally
        {
            session?.Close();
            await host.DisposeAsync();
            await simulator.StopAsync();
        }
    }

    [Fact]
    public async Task Server_ExposesBitDevice_AsBoolean()
    {
        var simulator = new MitsubishiMCSimulator(MitsubishiPLCSeries.QJ71E71_Binary_Station1);
        await simulator.StartAsync(0);
        var host = new OpcUaServerHost(new[] { CreateSource(simulator) });
        var configuration = await CreateClientConfigurationAsync();
        Session? session = null;
        try
        {
            await host.StartAsync();
            session = await ConnectAsync(configuration, host.EndpointUrl);

            var nsIndex = session.NamespaceUris.GetIndex(DeviceNodeManager.NamespaceUri);
            var m0 = new NodeId("M0", (ushort)nsIndex);

            ReadValue(session, m0).Should().Be(false);

            // OPC UA 経由で true を書き込む -> シミュレータのビットが立つ。
            WriteValue(session, m0, true);
            var raw = simulator.GetDeviceValue(new PLCAddress("M", 0, 1));
            raw.Should().NotBeNull();
            raw![0].Should().NotBe(0);
        }
        finally
        {
            session?.Close();
            await host.DisposeAsync();
            await simulator.StopAsync();
        }
    }

    [Fact]
    public async Task Server_AdvertisesBasic256Sha256Endpoint()
    {
        var simulator = new MitsubishiMCSimulator(MitsubishiPLCSeries.QJ71E71_Binary_Station1);
        await simulator.StartAsync(0);
        var host = new OpcUaServerHost(new[] { CreateSource(simulator) });
        var configuration = await CreateClientConfigurationAsync();
        try
        {
            await host.StartAsync();
            // セキュアエンドポイントの選択を要求し、Basic256Sha256 が提供されていることを確認する。
            var secured = CoreClientUtils.SelectEndpoint(configuration, host.EndpointUrl, true, 15000);
            secured.SecurityPolicyUri.Should().Be(SecurityPolicies.Basic256Sha256);
        }
        finally
        {
            await host.DisposeAsync();
            await simulator.StopAsync();
        }
    }
}
