# PLC Unified Simulator API Reference

PLC Unified Simulatorは、C#で開発されたPLCシミュレータで、三菱Q・iQシリーズ（MCプロトコル）とオムロンFINS（FINSプロトコル）に対応した統合シミュレーション環境を提供します。

## 主要コンポーネント

### Core Library (`PLCUnifiedSimulator.Core`)
PLC通信の基礎となるコアライブラリです。

- [`PLCAddress`](xref:PLCUnifiedSimulator.Core.PLCAddress) - PLCデバイスのアドレス表現
- [`PLCData`](xref:PLCUnifiedSimulator.Core.PLCData) - PLCデータの格納と変換
- [`IPLCProtocol`](xref:PLCUnifiedSimulator.Core.IPLCProtocol) - PLCプロトコルのインターフェース

### Mitsubishi Protocol (`PLCUnifiedSimulator.Protocols.Mitsubishi`)
三菱PLCとの通信を実装したプロトコルライブラリです。

- [`MitsubishiMCProtocol`](xref:PLCUnifiedSimulator.Protocols.Mitsubishi.MitsubishiMCProtocol) - MCプロトコル実装
- [`MitsubishiPLCSeries`](xref:PLCUnifiedSimulator.Protocols.Mitsubishi.MitsubishiPLCSeries) - サポート機種定義

### Omron Protocol (`PLCUnifiedSimulator.Protocols.Omron`)
オムロンPLCとの通信を実装したプロトコルライブラリです。

- [`OmronFINSProtocol`](xref:PLCUnifiedSimulator.Protocols.Omron.OmronFINSProtocol) - FINSプロトコル実装

### Simulators (`PLCUnifiedSimulator.Simulators`)
PLCシミュレータの実装です。

- [`PLCSimulatorBase`](xref:PLCUnifiedSimulator.Simulators.PLCSimulatorBase) - シミュレータ基底クラス
- [`MitsubishiMCSimulator`](xref:PLCUnifiedSimulator.Simulators.MitsubishiMCSimulator) - 三菱MCプロトコルシミュレータ
- [`OmronFINSSimulator`](xref:PLCUnifiedSimulator.Simulators.OmronFINSSimulator) - オムロンFINSプロトコルシミュレータ

### Hosting (`PLCUnifiedSimulator.Hosting`)
GUI・CLI・HTTP の共通基盤です。

- [`SimulatorManager`](xref:PLCUnifiedSimulator.Hosting.SimulatorManager) - 複数シミュレータの起動 / 停止 / 状態管理
- [`SimulatorApiEndpoints`](xref:PLCUnifiedSimulator.Hosting.SimulatorApiEndpoints) - REST API（`/api/*`）のマッピング
- [`InMemoryLogSink`](xref:PLCUnifiedSimulator.Hosting.InMemoryLogSink) - ログのリングバッファ（`/api/logs` のバックエンド）
- [`AppSettingsStore`](xref:PLCUnifiedSimulator.Hosting.AppSettingsStore) - UI 設定の永続化

### Web ホスト (`PLCUnifiedSimulator.Web`)
React SPA・REST API・SignalR を **1 つのポート** で配信するホストです。
`frontend/` を `npm run build` すると、ビルド時に `frontend/dist` が `wwwroot` へ取り込まれます。

```bash
npm run build --prefix frontend
dotnet run --project src/PLCUnifiedSimulator.Web
# → http://localhost:5080
```

| オプション | 説明 |
| --- | --- |
| `--port <n>` | 待ち受けポート（既定 `5080`） |
| `--bind <addr>` | バインドアドレス（既定 `localhost`。LAN 公開時はファイアウォールに注意） |
| `--config <path>` | 起動時に読み込むシミュレータ設定 JSON |
| `--settings <path>` | UI 設定の保存先（既定 `%LOCALAPPDATA%/PLCUnifiedSimulator/ui-settings.json`） |
| `--log-level <lvl>` | `Trace` / `Debug` / `Information` / `Warning` / `Error` |
| `--no-cli-bridge` | `POST /api/cli` を無効化 |
| `--path-root <dir>` | スナップショット / シナリオの書き込みを許可するルート（既定は起動時のカレントディレクトリ） |
| `--allow-any-path` | パス制限を撤廃（**非推奨**） |
| `--open` | 起動完了後に既定のブラウザで UI を開く |

## REST API

`/api` 配下の JSON API です。SPA はこの API のみを使用します。

| メソッド / パス | 内容 |
| --- | --- |
| `GET /api/catalog/protocols` | 対応プロトコル一覧 |
| `GET /api/catalog/series?protocol=<p>` | 機種一覧（カタログ非対応のプロトコルは空配列） |
| `GET /api/catalog/devices?protocol=<p>&series=<s>` | デバイス種別一覧 |
| `GET /api/simulators` | 起動中のシミュレータ一覧 |
| `POST /api/simulators` | シミュレータ起動（成功で `201 Created`） |
| `DELETE /api/simulators/{id}` | シミュレータ停止（存在しない ID は `404`） |
| `GET /api/devices/{id}/{type}/{address}?size=<n>` | デバイス読み取り |
| `PUT /api/devices/{id}/{type}/{address}?size=<n>` | デバイス書き込み（`word` / `bit` / `bytes`） |
| `GET /api/scenarios` | 適用中シナリオ一覧 |
| `POST /api/scenarios` | シナリオファイルの読み込み / 適用 |
| `POST /api/simulators/{id}/snapshot` | デバイス値のスナップショット保存 |
| `GET /api/stats` | スループットなどの統計 |
| `GET /api/logs?level=&source=&text=&after=&take=` | ログ検索（`take` は**最新 N 件**、時系列順） |
| `GET /api/logs/count` | ログ保持数とリング容量 |
| `DELETE /api/logs` | ログ全消去（`{ cleared }` を返す） |
| `GET /api/settings` / `PUT /api/settings` | UI 設定の取得 / 保存 |
| `POST /api/settings/reset` | UI 設定を既定値へ戻す |
| `GET /api/cli/commands` | CLI ブリッジで許可されたコマンド一覧 |
| `POST /api/cli` | CLI 互換コマンドの実行（`--no-cli-bridge` で無効化） |

ファイルパスを受け取る API（スナップショット / シナリオ）は、`--path-root` の配下に限定されます。
範囲外のパスは **403**、空のパスは **400** を返します。

### SignalR ハブ

`/hubs/live`（既定では `*` の CORS 設定下）。`LiveTicker` が統計とデバイス値を配信し、
SPA のライブストリームは接続が切れると REST のポーリングへ自動でフォールバックします。

## 使用方法

### 基本的な使用例

```csharp
using PLCUnifiedSimulator.Core;
using PLCUnifiedSimulator.Protocols.Mitsubishi;
using PLCUnifiedSimulator.Simulators;

// シミュレータの作成
var simulator = new MitsubishiMCSimulator();
await simulator.StartAsync(5000);

// プロトコルの作成と接続
var protocol = new MitsubishiMCProtocol();
await protocol.ConnectAsync("127.0.0.1", 5000);

// データの読み書き
var address = new PLCAddress("D", 100, 1);
await protocol.WriteAsync(address, BitConverter.GetBytes((short)1234));
var data = await protocol.ReadAsync(address);

// 切断
await protocol.DisconnectAsync();
await simulator.StopAsync();
```

### サポートされているデバイス

#### 三菱MCプロトコル
- **ビットデバイス**: X, Y, M, SM, L, F, C, B, SB, S
- **ワードデバイス**: D, SD, W, SW, Z, R, ZR, ZZ

#### オムロンFINSプロトコル
- **ビットデバイス**: IO, WR, HR, AR, TS, CS, TKB, TKS
- **ワードデバイス**: DM, EM, EB, IR, DR, TN, CN

## APIドキュメント

各クラスの詳細なAPIドキュメントは、左側のナビゲーションメニューから参照してください。

## 関連リンク

- [プロジェクト概要](../README.md)
- [GitHubリポジトリ](https://github.com/n-arc-studio/plc-unified-simulator)