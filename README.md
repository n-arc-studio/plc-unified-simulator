# PLC Unified Simulator

[![CI](https://github.com/n-arc-studio/plc-unified-simulator/workflows/CI/badge.svg)](https://github.com/n-arc-studio/plc-unified-simulator/actions/workflows/ci.yml)
[![codecov](https://codecov.io/gh/n-arc-studio/plc-unified-simulator/branch/master/graph/badge.svg)](https://codecov.io/gh/n-arc-studio/plc-unified-simulator)
[![.NET](https://img.shields.io/badge/.NET-8.0-512BD4?logo=dotnet)](https://dotnet.microsoft.com/download/dotnet/8.0)
[![License: MIT](https://img.shields.io/badge/License-MIT-yellow.svg)](https://opensource.org/licenses/MIT)

C# で開発されたマルチプロトコル PLC シミュレータ。三菱 MC、オムロン FINS、Modbus TCP、キーエンス SLMP に対応し、OPC UA サーバとしても動作します。

## 特徴

- **4 プロトコル対応** - 三菱 MC Protocol / オムロン FINS / Modbus TCP / キーエンス KV SLMP
- **OPC UA サーバ** - シミュレータの全デバイスを標準 OPC UA アドレス空間として公開（`None` / `Basic256Sha256`）
- **TCP / UDP デュアル通信** - 同一シミュレータで TCP・UDP を並行リッスン可能
- **ヘッドレス運用** - 設定ファイル + REST API で CI / Docker / スクリプトから制御
- **Web GUI** - React + Vite 製のフロントエンド（`frontend/`）。ブラウザで Windows / Linux / macOS から利用
- **クライアントモード** - フロントエンドのクライアント画面で実 PLC やシミュレータに接続・読み書き・監視
- **415 テスト** - 単体テスト + REST API / クライアント↔シミュレータ往復統合テスト

## クイックスタート

### 前提条件

- [.NET 8.0 SDK](https://dotnet.microsoft.com/download/dotnet/8.0)
- Node.js（`frontend/` の Web GUI を起動する場合のみ）

### 起動

```bash
git clone https://github.com/n-arc-studio/plc-unified-simulator.git
cd plc-unified-simulator

# コンソール版（インタラクティブ）
dotnet run --project src/PLCUnifiedSimulator.Console

# Web GUI（SPA + REST API + SignalR を 1 ポートで配信）
cd frontend
npm install
npm run build          # 成果物が src/PLCUnifiedSimulator.Web/wwwroot に取り込まれる
cd ..
dotnet run --project src/PLCUnifiedSimulator.Web
# → http://localhost:5080/

# 開発モード（Vite :5173 から :5080 の API / SignalR にプロキシ）
dotnet run --project src/PLCUnifiedSimulator.Web   # 1 つ目のターミナル
cd frontend && npm run dev                          # 2 つ目のターミナル → http://localhost:5173/
```

`--open` を付けると起動完了後に既定のブラウザが自動的に開きます。
その他のオプション（`--port` / `--bind` / `--config` / `--settings` / `--log-level` / `--no-cli-bridge` / `--path-root` / `--allow-any-path`）と REST API 一覧は [docs/index.md](./docs/index.md) を参照してください。

> v* タグからビルドされる Windows インストーラ（MSI）には Web GUI とコンソール版の両方が同梱され、
> スタートメニューから「PLC Unified Simulator」（ブラウザ自動で起動）と
> 「PLC Unified Simulator (Console)」を利用できます。

### シミュレータ起動（コマンドライン）

```bash
# 三菱 MC（デフォルト: ポート 5000）
dotnet run --project src/PLCUnifiedSimulator.Console -- mitsubishi

# オムロン FINS（デフォルト: ポート 9600）
dotnet run --project src/PLCUnifiedSimulator.Console -- omron

# Modbus TCP（デフォルト: ポート 502）
dotnet run --project src/PLCUnifiedSimulator.Console -- modbus

# キーエンス SLMP（デフォルト: ポート 5001）
dotnet run --project src/PLCUnifiedSimulator.Console -- keyence

# ポート指定
dotnet run --project src/PLCUnifiedSimulator.Console -- mitsubishi --port 5001
```

### ヘッドレス運用（設定ファイル + REST API）

```bash
dotnet run --project src/PLCUnifiedSimulator.Console -- --config examples/simulator.json
```

`examples/simulator.json`:

```json
{
  "simulators": [
    { "protocol": "mitsubishi", "series": "QJ71E71_Binary_Station1", "tcp": 5000, "udp": 5000 },
    { "protocol": "omron", "tcp": 9600, "udp": 9600 },
    { "protocol": "modbus", "tcp": 502 },
    { "protocol": "keyence", "tcp": 5001 }
  ],
  "api": { "enabled": true, "port": 8080 },
  "logging": { "level": "Information" }
}
```

REST API でデバイスを読み書き:

```bash
# 起動中のシミュレータ一覧
curl http://localhost:8080/api/simulators

# D0 に 1234 を書き込み
curl -X PUT http://localhost:8080/api/devices/mitsubishi-0/D/0 \
  -H "Content-Type: application/json" -d '{"word": 1234}'

# D0 を読み取り
curl http://localhost:8080/api/devices/mitsubishi-0/D/0
```

### Docker

```bash
docker build -t plc-unified-simulator .
docker run -p 4840:4840 plc-unified-simulator
```

OPC UA 標準ポート 4840 でシミュレータの全デバイスが公開されます。環境変数 `OPCUA_PORT` / `OPCUA_PKI_ROOT` で設定変更可能です。

## ライブラリとして使う

### NuGet

```bash
dotnet add package PLCUnifiedSimulator.Core
dotnet add package PLCUnifiedSimulator.Protocols.Mitsubishi
dotnet add package PLCUnifiedSimulator.Protocols.Omron
dotnet add package PLCUnifiedSimulator.Simulators
```

### コード例

```csharp
using PLCUnifiedSimulator.Protocols.Mitsubishi;
using PLCUnifiedSimulator.Simulators;

// シミュレータ起動
var simulator = new MitsubishiMCSimulator();
simulator.SetDeviceValue(new PLCAddress("D", 0, 1), BitConverter.GetBytes((short)1234));
await simulator.StartAsync(5000);

// クライアント接続
var client = new MitsubishiMCProtocol();
await client.ConnectAsync("127.0.0.1", 5000);

var data = await client.ReadAsync(new PLCAddress("D", 0, 1));
Console.WriteLine($"D0 = {data.GetValue<short>()}");  // 1234

await client.WriteAsync(new PLCAddress("D", 1, 1), BitConverter.GetBytes((short)5678));
await client.DisconnectAsync();
```

## REST API

| メソッド | パス | 説明 |
| --- | --- | --- |
| GET | `/api/simulators` | 起動中のシミュレータ一覧 |
| POST | `/api/simulators` | シミュレータ起動 |
| DELETE | `/api/simulators/{id}` | シミュレータ停止 |
| GET | `/api/devices/{id}/{type}/{address}` | デバイス値読み取り |
| PUT | `/api/devices/{id}/{type}/{address}` | デバイス値設定 |
| GET | `/api/scenarios` | 適用中シナリオ一覧 |
| POST | `/api/scenarios` | シナリオ読込・適用 |

## プロジェクト構造

```
.
├── src/
│   ├── PLCUnifiedSimulator.Core/              # 共通インターフェース / データモデル
│   ├── PLCUnifiedSimulator.Protocols.Mitsubishi/
│   ├── PLCUnifiedSimulator.Protocols.Omron/
│   ├── PLCUnifiedSimulator.Protocols.Modbus/
│   ├── PLCUnifiedSimulator.Protocols.Keyence/
│   ├── PLCUnifiedSimulator.Simulators/        # シミュレータ実装
│   ├── PLCUnifiedSimulator.Hosting/           # ヘッドレス運用基盤（設定 + REST API）
│   ├── PLCUnifiedSimulator.OpcUa/             # OPC UA サーバ
│   ├── PLCUnifiedSimulator.OpcUaServer/       # OPC UA 起動ホスト（Docker 用）
│   └── PLCUnifiedSimulator.Console/           # コンソールアプリ
├── tests/
│   └── PLCUnifiedSimulator.Tests/             # 単体・統合テスト
├── frontend/                                  # React フロントエンド（Web GUI）
├── examples/                                  # 設定ファイル例
├── docs/                                      # DocFX ドキュメント
└── PLCUnifiedSimulator.sln
```

## テスト

```bash
# 全テスト実行
dotnet test

# カバレッジ付き
dotnet test --collect:"XPlat Code Coverage"
```

## ドキュメント

- [API リファレンス](https://n-arc-studio.github.io/plc-unified-simulator/)
- [リリース一覧](https://github.com/n-arc-studio/plc-unified-simulator/releases)

## 対応プロトコル

| プロトコル | 対応状況 |
| --- | --- |
| 三菱 MC Protocol（Q / iQ-R / iQ-F / QnA） | ✅ |
| オムロン FINS（CP / CJ / CS） | ✅ |
| Modbus TCP | ✅ |
| キーエンス KV SLMP | ✅ |
| OPC UA Server | ✅ |
| S7comm（Siemens） | ❌ 対応予定なし |
| EtherNet/IP（Rockwell） | ❌ 対応予定なし |

## 開発環境

- .NET 8.0 SDK
- Visual Studio 2022 / VS Code
- xUnit テストランナー

## 貢献

プルリクエストや Issue の報告を歓迎します。

1. このリポジトリをフォーク
2. フィーチャーブランチを作成（`git checkout -b feature/AmazingFeature`）
3. 変更をコミット（`git commit -m 'Add some AmazingFeature'`）
4. ブランチにプッシュ（`git push origin feature/AmazingFeature`）
5. プルリクエストを開く

## ライセンス

[MIT](LICENSE) © n-arc-studio
