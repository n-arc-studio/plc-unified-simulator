using System.Net;
using System.Net.Sockets;
using Opc.Ua;
using Opc.Ua.Configuration;

namespace PLCUnifiedSimulator.OpcUa;

/// <summary>
/// <see cref="OpcUaSimulatorServer"/> のライフサイクル管理（起動・停止）と
/// アプリケーション設定（セキュリティポリシー・自己署名証明書）の構築を行うホスト (#47)。
/// </summary>
public sealed class OpcUaServerHost : IAsyncDisposable
{
    private readonly IReadOnlyList<SimulatorDeviceSource> _sources;
    private readonly string _pkiRoot;
    private ApplicationInstance? _application;

    /// <summary>サーバがリッスンしている OPC UA エンドポイント URL。</summary>
    public string EndpointUrl { get; private set; } = string.Empty;

    /// <summary>
    /// <param name="sources">公開するシミュレータの一覧。</param>
    /// <param name="pkiRoot">証明書ストアのルート。未指定時は一時ディレクトリ。</param>
    /// <param name="port">リッスンポート。0 の場合は空きポートを自動選択。</param>
    /// </summary>
    public OpcUaServerHost(
        IReadOnlyList<SimulatorDeviceSource> sources,
        string? pkiRoot = null,
        int port = 0)
    {
        _sources = sources;
        _pkiRoot = pkiRoot ?? Path.Combine(Path.GetTempPath(), "plc-unified-simulator-opcua-pki", Guid.NewGuid().ToString("N"));
        var selectedPort = port != 0 ? port : FindFreePort();
        EndpointUrl = $"opc.tcp://localhost:{selectedPort}/plc-unified-simulator";
    }

    /// <summary>サーバを起動する。</summary>
    public async Task StartAsync(CancellationToken cancellationToken = default)
    {
        var configuration = BuildConfiguration();
        await configuration.ValidateAsync(ApplicationType.Server, cancellationToken).ConfigureAwait(false);

        _application = new ApplicationInstance(configuration)
        {
            ApplicationType = ApplicationType.Server,
        };

        // 自己署名証明書を自動生成する（Basic256Sha256 等の SignAndEncrypt に必要）。
        await _application.CheckApplicationInstanceCertificatesAsync(true)
            .ConfigureAwait(false);

        var server = new OpcUaSimulatorServer(_sources);
        await _application.StartAsync(server).ConfigureAwait(false);
    }

    /// <summary>サーバを停止する。</summary>
    public async Task StopAsync()
    {
        if (_application != null)
        {
            await _application.StopAsync().ConfigureAwait(false);
            _application = null;
        }
    }

    /// <inheritdoc/>
    public async ValueTask DisposeAsync()
    {
        await StopAsync().ConfigureAwait(false);
        GC.SuppressFinalize(this);
    }

    private ApplicationConfiguration BuildConfiguration()
    {
        return new ApplicationConfiguration
        {
            ApplicationName = "PLC Unified Simulator OPC UA",
            ApplicationUri = "urn:plc-unified-simulator:opcua",
            ProductUri = "https://github.com/n-arc-studio/plc-unified-simulator",
            ApplicationType = ApplicationType.Server,
            SecurityConfiguration = new SecurityConfiguration
            {
                ApplicationCertificate = new CertificateIdentifier
                {
                    StoreType = CertificateStoreType.Directory,
                    StorePath = Path.Combine(_pkiRoot, "own"),
                    SubjectName = "CN=PLCUnifiedSimulator, O=PLC Unified Simulator, C=JP",
                },
                TrustedIssuerCertificates = new CertificateTrustList
                {
                    StoreType = CertificateStoreType.Directory,
                    StorePath = Path.Combine(_pkiRoot, "issuer"),
                },
                TrustedPeerCertificates = new CertificateTrustList
                {
                    StoreType = CertificateStoreType.Directory,
                    StorePath = Path.Combine(_pkiRoot, "trusted"),
                },
                RejectedCertificateStore = new CertificateTrustList
                {
                    StoreType = CertificateStoreType.Directory,
                    StorePath = Path.Combine(_pkiRoot, "rejected"),
                },
                AutoAcceptUntrustedCertificates = true,
                RejectSHA1SignedCertificates = true,
                MinimumCertificateKeySize = 2048,
            },
            ServerConfiguration = new ServerConfiguration
            {
                BaseAddresses = new StringCollection { EndpointUrl },
                SecurityPolicies = new ServerSecurityPolicyCollection
                {
                    new ServerSecurityPolicy
                    {
                        SecurityMode = MessageSecurityMode.None,
                        SecurityPolicyUri = SecurityPolicies.None,
                    },
                    new ServerSecurityPolicy
                    {
                        SecurityMode = MessageSecurityMode.SignAndEncrypt,
                        SecurityPolicyUri = SecurityPolicies.Basic256Sha256,
                    },
                },
            },
            TransportQuotas = new TransportQuotas
            {
                OperationTimeout = 15000,
                MaxStringLength = 1048576,
                MaxByteStringLength = 1048576,
            },
            ClientConfiguration = new ClientConfiguration
            {
                DefaultSessionTimeout = 60000,
            },
            TraceConfiguration = new TraceConfiguration
            {
                TraceMasks = 0,
            },
            DisableHiResClock = true,
        };
    }

    /// <summary>一時的にバインドして空きポートを確保する。</summary>
    private static int FindFreePort()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();
        return port;
    }
}
