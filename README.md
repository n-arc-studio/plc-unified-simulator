# PLC Unified Simulator

[![CI](https://github.com/n-arc-studio/plc-unified-simulator/workflows/CI/badge.svg)](https://github.com/n-arc-studio/plc-unified-simulator/actions/workflows/ci.yml)
[![Release](https://github.com/n-arc-studio/plc-unified-simulator/workflows/Release/badge.svg)](https://github.com/n-arc-studio/plc-unified-simulator/actions/workflows/release.yml)
[![codecov](https://codecov.io/gh/n-arc-studio/plc-unified-simulator/branch/master/graph/badge.svg)](https://codecov.io/gh/n-arc-studio/plc-unified-simulator)
[![License: MIT](https://img.shields.io/badge/License-MIT-yellow.svg)](https://opensource.org/licenses/MIT)
[![API Docs](https://img.shields.io/badge/API%20Docs-GitHub%20Pages-blue)](https://n-arc-studio.github.io/plc-unified-simulator/)

C#で開発されたPLCシミュレータ。三菱Q・iQシリーズ（MCプロトコル）、オムロンFINS（FINSプロトコル）、Modbus TCP、キーエンスKV（SLMP）に対応した統合シミュレーション環境を提供します。シミュレータは OPC UA サーバとしても動作し、標準クライアントから全デバイスにアクセスできます。

## 機能

### サポートプロトコル
- **三菱MCプロトコル**: Q・iQシリーズPLC対応
- **オムロンFINSプロトコル**: CPシリーズ、CJシリーズ等対応
- **Modbus TCP**: コイル / ディスクリート入力 / holding / input レジスタ対応
- **キーエンスKV SLMP**: R / X / Y / DM / TM / CM デバイス対応（MC 3E バイナリフレーム）
- **OPC UA サーバ**: シミュレータの全デバイスをアドレス空間として公開。セキュリティポリシー `None` / `Basic256Sha256` 対応、自己署名証明書の自動生成

### 主要機能
- PLCデバイスの読み取り（Read）
- PLCデバイスの書き込み（Write）
- 複数デバイスの一括読み書き
- リアルタイムシミュレーション
- TCP/UDP通信対応（デュアルプロトコル）
- 非同期通信による高性能処理
- 包括的なテストカバレッジ

## プロジェクト構造

```
PLCUnifiedSimulator/
├── src/
│   ├── PLCUnifiedSimulator.Core/           # コアライブラリ
│   ├── PLCUnifiedSimulator.Protocols.Mitsubishi/  # 三菱MCプロトコル
│   ├── PLCUnifiedSimulator.Protocols.Omron/       # オムロンFINSプロトコル
│   ├── PLCUnifiedSimulator.Protocols.Modbus/      # Modbus TCP
│   ├── PLCUnifiedSimulator.Protocols.Keyence/     # キーエンスKV SLMP
│   ├── PLCUnifiedSimulator.Simulators/     # シミュレータ実装
│   ├── PLCUnifiedSimulator.Hosting/        # ヘッドレス運用基盤（設定ファイル + REST API）
│   ├── PLCUnifiedSimulator.OpcUa/          # OPC UA サーバ（デバイス公開）
│   ├── PLCUnifiedSimulator.OpcUaServer/    # OPC UA サーバ起動ホスト（Docker 用）
│   ├── PLCUnifiedSimulator.Console/        # コンソールアプリケーション
│   └── PLCUnifiedSimulator.GUI.Avalonia/   # クロスプラットフォーム GUI
├── tests/
│   ├── PLCUnifiedSimulator.Tests/          # 単体・統合テスト
│   └── PLCUnifiedSimulator.GUI.Tests/      # GUI ヘッドレス統合テスト
└── PLCUnifiedSimulator.sln                 # ソリューションファイル
```

## 技術仕様

- **.NET**: 8.0
- **C#**: 12
- **通信方式**: TCP/UDP（デュアルプロトコル対応）
- **プログラミング**: 非同期プログラミング（async/await）
- **テスト**: xUnit + FluentAssertions

## 使用方法

### ビルド

```bash
dotnet build
```

### テスト実行

```bash
dotnet test
```

### シミュレータ起動

#### GUIアプリケーション（推奨）
```bash
dotnet run --project src/PLCUnifiedSimulator.GUI.Avalonia
```

**Material Design 3.0 カラーシステム**を適用した、モダンでレスポンシブなクロスプラットフォーム対応GUIアプリケーション。

**主な特徴:**
- 🎨 **Material 3 テーマ**: Avalonia の Fluent テーマをベースに、Material Design 3.0 のカラートークン（Primary / Surface / Container / Outline 等）を適用
- 📱 **レスポンシブ**: タブレット・デスクトップ・小画面に最適化
- ⚡ **インタラクティブ**: スムーズなホバーエフェクトとアニメーション

**機能タブ:**
- **シミュレータ管理**: PLCシリーズ選択、個別/一括開始・停止
- **テストデータ**: デバイス値の設定・確認、デフォルトテストデータ一括設定
- **プロトコル設定**: 三菱MC・オムロンFINS各種パラメータ設定
- **クライアント**: 実 PLC / 起動中のシミュレータへ TCP 接続し、デバイスを読み書き・継続監視
- **ログ**: リアルタイムアクティビティ表示・ログクリア

##### クライアントモード（#25）

GUI 内蔵のクライアントとして、実 PLC や別途起動したシミュレータへ TCP で接続できます。

- **接続**: プロトコル（三菱MC / オムロンFINS）・シリーズ・ホスト・ポートを指定して接続／切断
- **読み書き**: デバイス種別（D / M など）と番号を指定して 1 回読み取り・書き込み。読込結果は 10 進と 16 進で表示
- **継続監視**: 監視リストに追加したデバイスを一定間隔（既定 1000ms）で自動読み取りし、一覧にリアルタイム表示
- 接続失敗時も例外を投げず UI はフリーズしません（接続・読み書きは内部タイムアウト付きの非同期通信）

接続先には本リポジトリのシミュレータをそのまま使えます。例：コンソールで `mitsubishi` をポート 5000 で起動し、GUI のクライアントタブで `127.0.0.1:5000` に接続すると読み書き・監視が動作します。

#### コンソール（インタラクティブモード）
```bash
dotnet run --project src/PLCUnifiedSimulator.Console
```

#### コマンドラインモード

##### ヘルプ表示
```bash
dotnet run --project src/PLCUnifiedSimulator.Console -- --help
```

##### 三菱MCプロトコルシミュレータ起動
```bash
# デフォルト設定（ポート5000、QJ71E71_Binary_Station1）
dotnet run --project src/PLCUnifiedSimulator.Console -- mitsubishi

# カスタムポート指定
dotnet run --project src/PLCUnifiedSimulator.Console -- mitsubishi --port 5001

# シリーズ指定
dotnet run --project src/PLCUnifiedSimulator.Console -- mitsubishi --series FX5U_CPU_Binary --port 5002
```

##### オムロンFINSプロトコルシミュレータ起動
```bash
# デフォルト設定（ポート9600）
dotnet run --project src/PLCUnifiedSimulator.Console -- omron

# カスタムポート指定
dotnet run --project src/PLCUnifiedSimulator.Console -- omron --port 9601
```

##### ヘッドレス運用（設定ファイル + REST API）

GUI 無しで複数シミュレータを同時起動し、REST API で遠隔制御できます（CI・Docker・スクリプト向け）。
設定ファイル（例: `examples/simulator.json`）を `--config` で指定して起動します。

```bash
dotnet run --project src/PLCUnifiedSimulator.Console -- --config examples/simulator.json
```

`simulator.json` の例:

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

起動すると、指定した全シミュレータがリッスン開始し、REST API（ASP.NET Core Minimal API）が公開されます。

**REST API エンドポイント**

| メソッド | パス | 内容 |
| --- | --- | --- |
| GET | `/api/simulators` | 起動中のシミュレータ一覧 |
| POST | `/api/simulators` | シミュレータ起動（設定 JSON をボディに渡す） |
| DELETE | `/api/simulators/{id}` | シミュレータ停止 |
| GET | `/api/devices/{id}/{type}/{address}` | デバイス値読み取り（`?size=` で語数指定可） |
| PUT | `/api/devices/{id}/{type}/{address}` | デバイス値設定（`word` / `bit` / `bytes` のいずれか） |
| GET | `/api/scenarios` | 適用中シナリオ一覧 |
| POST | `/api/scenarios` | シナリオ読込・適用（`simulatorId` と `path`） |

```bash
# 起動中のシミュレータ一覧
curl http://localhost:8080/api/simulators

# D0 に 1234 を書き込み
curl -X PUT http://localhost:8080/api/devices/mitsubishi-0/D/0 \
  -H "Content-Type: application/json" -d '{"word": 1234}'

# D0 を読み取り
curl http://localhost:8080/api/devices/mitsubishi-0/D/0
```

設定ロジックは `PLCUnifiedSimulator.Hosting` パッケージに集約されており、Console / GUI 双方から参照されます。

##### 使用可能なPLCシリーズ
- `QJ71E71_Binary_Station1` - MELSEC-Q/L/iQ-Rシリーズ アクセス局1 (バイナリ)
- `QJ71E71_Binary_Station2` - MELSEC-Q/L/iQ-Rシリーズ アクセス局2 (バイナリ)
- `QJ71E71_Binary_Station3` - MELSEC-Q/L/iQ-Rシリーズ アクセス局3 (バイナリ)
- `QJ71E71_ASCII_Station1` - MELSEC-Q/L/iQ-Rシリーズ アクセス局1 (ASCII)
- `QJ71E71_ASCII_Station2` - MELSEC-Q/L/iQ-Rシリーズ アクセス局2 (ASCII)
- `QJ71E71_ASCII_Station3` - MELSEC-Q/L/iQ-Rシリーズ アクセス局3 (ASCII)
- `FX5U_CPU_Binary` - MELSEC iQ-Fシリーズ FX5U (CPUポートバイナリ)
- `FX5U_CPU_ASCII` - MELSEC iQ-Fシリーズ FX5U (CPUポートASCII)
- `AJ71QE71_Station1` - MELSEC-QnAシリーズ アクセス局1
- `AJ71QE71_Station2` - MELSEC-QnAシリーズ アクセス局2

### 基本的な使用例

#### 1. 三菱MCプロトコルシミュレータ

```csharp
var simulator = new MitsubishiMCSimulator();

// 初期データ設定
simulator.SetDeviceValue(new PLCAddress("D", 0, 1), BitConverter.GetBytes((short)1234));
simulator.SetDeviceValue(new PLCAddress("M", 0, 1), new byte[] { 0x01, 0x00 });

// TCP接続のみ開始（ポート5007）
await simulator.StartAsync(5007);

// UDP接続のみ開始（ポート5008）
await simulator.StartUdpAsync(5008);

// TCP/UDP両方同時開始（TCPポート5007、UDPポート5008）
await simulator.StartBothAsync(5007, 5008);
```

#### 2. オムロンFINSプロトコルシミュレータ

```csharp
var simulator = new OmronFINSSimulator();

// 初期データ設定
simulator.SetDeviceValue(new PLCAddress("D", 0, 1), BitConverter.GetBytes((short)9999));
simulator.SetDeviceValue(new PLCAddress("C", 0, 1), new byte[] { 0x01, 0x00 });

// TCP接続のみ開始（ポート9600）
await simulator.StartAsync(9600);

// UDP接続のみ開始（ポート9601）
await simulator.StartUdpAsync(9601);

// TCP/UDP両方同時開始（TCPポート9600、UDPポート9601）
await simulator.StartBothAsync(9600, 9601);
```

#### 3. クライアント接続例

```csharp
// 三菱MCプロトコルクライアント（TCP接続）
var tcpClient = new MitsubishiMCProtocol();
await tcpClient.ConnectAsync("127.0.0.1", 5007);

// データ読み取り
var data = await tcpClient.ReadAsync(new PLCAddress("D", 0, 1));
var value = data.GetValue<short>();

// データ書き込み
var writeData = BitConverter.GetBytes((short)5678);
await tcpClient.WriteAsync(new PLCAddress("D", 1, 1), writeData);

await tcpClient.DisconnectAsync();

// 三菱MCプロトコルクライアント（UDP接続）
var udpClient = new MitsubishiMCProtocol();
await udpClient.ConnectUdpAsync("127.0.0.1", 5008);

// UDP通信でのデータ読み取り・書き込み
var udpData = await udpClient.ReadAsync(new PLCAddress("D", 0, 1));
await udpClient.WriteAsync(new PLCAddress("D", 1, 1), writeData);

await udpClient.DisconnectAsync();
```

## 通信プロトコル対応

### TCP/UDP デュアルプロトコル
- **TCP通信**: 安定した接続型通信（従来からサポート）
- **UDP通信**: 高速な非接続型通信（新機能）
- **同時動作**: TCP/UDPを同じシミュレータで並行実行可能
- **プロトコル透過性**: 同一APIでTCP/UDP切り替え可能

### 通信方式の選択指針
- **TCP推奨**: 確実なデータ配送が必要な制御システム
- **UDP推奨**: リアルタイム性を重視する監視システム
- **両方併用**: 制御用TCP + 監視用UDPの混在構成

## サポートデバイス

### 三菱MCプロトコル（全28デバイス対応）

#### 📟 リレーデバイス（ビット型）
| デバイス | 名称 | 説明 | 機種対応 |
|----------|------|------|----------|
| **X** | 入力リレー | 外部入力信号 | 🟢 全シリーズ |
| **Y** | 出力リレー | 外部出力信号 | 🟢 全シリーズ |
| **M** | 内部リレー | 内部制御用リレー | 🟢 全シリーズ |
| **SM** | 特殊内部リレー | システム用特殊リレー | 🟡 上位機種のみ |
| **L** | ラッチリレー | 停電保持リレー | 🟢 全シリーズ |
| **F** | アナンシエータ | 警報・表示用 | 🟡 機種により制限 |
| **C** | カウンタ | カウンタ接点 | 🟢 全シリーズ |
| **B** | リンクリレー | ネットワーク間リンク | 🟡 ネットワーク機能付き |
| **SB** | リンク特殊リレー | リンク用特殊リレー | 🟡 ネットワーク機能付き |
| **S** | ステップリレー | シーケンス制御用 | 🟢 全シリーズ |

#### ⏱️ タイマ・カウンタ関連
| デバイス | 名称 | 説明 | 機種対応 |
|----------|------|------|----------|
| **TS** | タイマ接点 | タイマ動作接点 | 🟢 全シリーズ |
| **TC** | タイマコイル | タイマ制御コイル | 🟢 全シリーズ |
| **TN** | タイマ現在値 | タイマカウント値 | 🟢 全シリーズ |
| **SS** | アナンシエータ接点 | 警報接点 | 🟡 機種により制限 |
| **SC** | アナンシエータコイル | 警報制御コイル | 🟡 機種により制限 |
| **SN** | アナンシエータ現在値 | 警報カウント値 | 🟡 機種により制限 |
| **CS** | カウンタ接点 | カウンタ動作接点 | 🟢 全シリーズ |
| **CC** | カウンタコイル | カウンタ制御コイル | 🟢 全シリーズ |
| **CN** | カウンタ現在値 | カウンタ値 | 🟢 全シリーズ |

#### 🗂️ レジスタデバイス（ワード型）
| デバイス | 名称 | 説明 | 機種対応 |
|----------|------|------|----------|
| **D** | データレジスタ | 汎用データ格納 | 🟢 全シリーズ |
| **SD** | 特殊データレジスタ | システム用データ | 🟡 上位機種のみ |
| **W** | リンクレジスタ | ネットワーク間データ | 🟡 ネットワーク機能付き |
| **SW** | リンク特殊レジスタ | リンク用特殊データ | 🟡 ネットワーク機能付き |
| **Z** | インデックスレジスタ | アドレス修飾用 | 🟢 全シリーズ |
| **R** | ファイルレジスタ | 大容量データ格納 | 🟡 機種により制限 |
| **ZR** | ファイルレジスタ拡張 | 拡張ファイル領域 | 🟡 上位機種のみ |
| **ZZR** | ファイルレジスタ拡張2 | 超大容量ファイル領域 | 🔴 最上位機種のみ |

#### 🏭 通信検証状況（クライアント↔シミュレータ往復テストに基づく）

上記の各デバイス表は**サポートするデバイスコードの定義**であり、実際に通信できることを意味しません。通信の正しさは、クライアント実装とシミュレータを同一プロセスで往復させる統合テスト（[#26](https://github.com/n-arc-studio/plc-unified-simulator/issues/26)）で検証できた下記の構成に限られます。

| 構成 | TCP | UDP |
|------|:---:|:---:|
| MC バイナリ（QJ71E71_Binary_Station1）ワード (D) | 🟢 検証済み | 🟢 検証済み |
| MC バイナリ（QJ71E71_Binary_Station1）ビット (M) | 🟢 検証済み | 🟢 検証済み |
| MC ASCII（QJ71E71_ASCII_Station1）ワード (D) | 🟢 検証済み | 🟢 検証済み |
| オムロン FINS ワード (DM / W) | 🟢 検証済み | 🟢 検証済み |
| 上記以外のデバイス・シリーズ | ⚪ 未検証 | ⚪ 未検証 |

> 🟢 = 往復テストで読み書き検証済み　⚪ = 未検証（デバイスコードは定義済みだが通信検証は未実施）

#### ⚠️ エラーハンドリング
- **未サポートデバイス**: `NotSupportedException`で適切なエラーメッセージ
- **機種固有制限**: サポートデバイス一覧を含むエラー情報
- **事前チェック**: `IsDeviceSupported()`メソッドによる安全なアクセス

#### 💡 デバイス使用例

```csharp
// 機種に応じたプロトコル初期化
var protocol = new MitsubishiMCProtocol(MitsubishiPLCSeries.QJ71E71_Binary_Station1);

// 事前チェック（推奨）
if (protocol.IsDeviceSupported("ZZR")) 
{
    var data = await protocol.ReadAsync(new PLCAddress("ZZR", 100, 1));
    Console.WriteLine($"ZZRデバイス読み取り成功: {data.GetValue<short>()}");
}
else 
{
    Console.WriteLine("ZZRデバイスは現在の機種でサポートされていません");
}

// サポートデバイス一覧取得
var supportedDevices = protocol.GetSupportedDevices();
Console.WriteLine($"サポートデバイス数: {supportedDevices.Count}");
foreach (var device in supportedDevices)
{
    var deviceType = device.Value.IsWordDevice ? "ワード" : "ビット";
    Console.WriteLine($"  {device.Key}: {deviceType}デバイス (コード: 0x{device.Value.Code:X2})");
}

// エラーハンドリング例
try 
{
    await protocol.ReadAsync(new PLCAddress("UNKNOWN", 0, 1));
}
catch (NotSupportedException ex) 
{
    Console.WriteLine($"エラー: {ex.Message}");
    // → "デバイス 'UNKNOWN' は MELSEC-Q/L/iQ-Rシリーズ でサポートされていません。
    //    サポートされているデバイス: X, Y, M, SM, L, F, C, B, SB, S, ..."
}
```

### オムロンFINSプロトコル（19デバイス対応）

#### 📟 リレーデバイス（ビット型）
| デバイス | 名称 | メモリ領域コード | 説明 |
|----------|------|----------------|------|
| **IO** | 入出力リレー | 0xB0 | チャネルI/O入出力リレー |
| **WR** | 内部補助リレー | 0xB1 | 内部制御用補助リレー |
| **HR** | 保持リレー | 0xB2 | 電源断でも保持されるリレー |
| **AR** | 補助記憶リレー | 0xB3 | 補助記憶用リレー |

#### ⏱️ タイマ・カウンタ関連
| デバイス | 名称 | メモリ領域コード | 説明 |
|----------|------|----------------|------|
| **TS** | タイマアップフラグ | 0x09 | タイマ動作完了フラグ |
| **CS** | カウンタアップフラグ | 0x09 | カウンタ動作完了フラグ |
| **TN** | タイマ現在値 | 0x89 | タイマのカウント値 |
| **CN** | カウンタ現在値 | 0x89 | カウンタのカウント値 |

#### 🗂️ レジスタデバイス（ワード型）
| デバイス | 名称 | メモリ領域コード | 説明 |
|----------|------|----------------|------|
| **DM** | データメモリ | 0x82 | 汎用データ格納領域 |
| **EM** | 拡張メモリ | 0x98 | 拡張データメモリ（カレントバンク） |
| **EB** | 拡張メモリ（バンク指定） | 0xA0 | 拡張メモリ（バンク指定） |
| **IR** | インデックスレジスタ | 0xDC | アドレス修飾用レジスタ |
| **DR** | データレジスタ | 0xBC | 汎用データレジスタ |

#### 🎯 タスク・フラグ関連
| デバイス | 名称 | メモリ領域コード | 説明 |
|----------|------|----------------|------|
| **TKB** | タスクフラグ（ビット） | 0x06 | タスク制御用ビットフラグ |
| **TKS** | タスクフラグ（ステータス） | 0x46 | タスク制御用ステータス |

#### 🔄 後方互換デバイス
| デバイス | 名称 | メモリ領域コード | 対応デバイス |
|----------|------|----------------|-------------|
| **W** | WR領域（旧表記） | 0x31 | WRと同等 |
| **H** | HR領域（旧表記） | 0x32 | HRと同等 |
| **A** | AR領域（旧表記） | 0x33 | ARと同等 |
| **C** | カウンタ（旧表記） | 0x09 | TS/CSと同等 |

#### 💡 デバイス使用例

```csharp
var simulator = new OmronFINSSimulator();

// 拡張デバイスの使用例
simulator.SetDeviceValue(new PLCAddress("IO", 100, 1), BitConverter.GetBytes((short)1));     // 入出力リレー
simulator.SetDeviceValue(new PLCAddress("DM", 200, 1), BitConverter.GetBytes((short)1234));  // データメモリ
simulator.SetDeviceValue(new PLCAddress("TN", 10, 1), BitConverter.GetBytes((short)500));    // タイマ現在値
simulator.SetDeviceValue(new PLCAddress("EM", 0, 1), BitConverter.GetBytes((short)9999));    // 拡張メモリ

// 後方互換デバイスの使用例（同じ動作）
simulator.SetDeviceValue(new PLCAddress("W", 100, 1), BitConverter.GetBytes((short)1));      // WR領域（旧表記）
simulator.SetDeviceValue(new PLCAddress("C", 10, 1), BitConverter.GetBytes((short)500));     // カウンタ（旧表記）

// サポートデバイス一覧取得
var supportedDevices = simulator.GetSupportedDevices();
Console.WriteLine($"サポートデバイス数: {supportedDevices.Count}");
foreach (var device in supportedDevices)
{
    Console.WriteLine($"  {device.Key}: メモリ領域コード 0x{device.Value:X2}");
}
```

#### ⚠️ メモリ領域コードの注意点
- **同じコードの共有**: TS/CS、TN/CNは同じメモリ領域コードを使用
- **後方互換性**: W/H/A/Cは旧表記のデバイス名としてサポート
- **拡張デバイス**: IO/WR/HR/AR等の新しいデバイスは0xB0-0xBCの範囲を使用

## インストール

### リリースバイナリ

[Releases](https://github.com/n-arc-studio/plc-unified-simulator/releases) から各プラットフォーム用のビルド済みバイナリをダウンロードできます。

#### Console（ターミナル版）

- Windows (x64): `plc-simulator-console-win-x64.zip`
- Linux (x64): `plc-simulator-console-linux-x64.tar.gz`
- 共通（.NET 8 ランタイムが必要）: `plc-simulator-console-framework-dependent.zip`

#### GUI（Avalonia クロスプラットフォーム版）

- Windows (x64): `plc-simulator-gui-win-x64.zip`
- Linux (x64): `plc-simulator-gui-linux-x64.tar.gz`
- macOS (Apple Silicon): `plc-simulator-gui-osx-arm64.tar.gz`

> Console と GUI は別アーカイブに分離しています。GUI 版には SkiaSharp / HarfBuzz などの
> ネイティブライブラリが同梱されるため、GUI を使わない場合は Console 版をご利用ください。

##### GUI の実行要件

- **Linux**: X11 もしくは Wayland のデスクトップセッションとグラフィックスドライバが必要です。
  最小構成の環境では次のライブラリを追加でインストールしてください。
  （Debian/Ubuntu 例: `sudo apt install libx11-6 libxcb1 libxkbcommon0`）
- **macOS**: 未署名バイナリのため初回起動は Gatekeeper にブロックされます。
  右クリック →「開く」で許可するか、`xattr -dr com.apple.quarantine <アプリ名>` で隔離属性を解除してください。

### NuGet パッケージ

ライブラリのみを自分のプロジェクトに組み込みたい場合は、NuGet で各パッケージを参照できます。

| パッケージ | 内容 |
| --- | --- |
| `PLCUnifiedSimulator.Core` | 共通インターフェース / データモデル |
| `PLCUnifiedSimulator.Protocols.Mitsubishi` | 三菱 MC Protocol クライアント |
| `PLCUnifiedSimulator.Protocols.Omron` | オムロン FINS Protocol クライアント |
| `PLCUnifiedSimulator.Simulators` | 三菱 / オムロン シミュレータ |

```bash
dotnet add package PLCUnifiedSimulator.Core
dotnet add package PLCUnifiedSimulator.Protocols.Mitsubishi
dotnet add package PLCUnifiedSimulator.Protocols.Omron
dotnet add package PLCUnifiedSimulator.Simulators
```

> シミュレータだけを使いたい場合は `PLCUnifiedSimulator.Simulators` を参照すれば、
> Console / GUI を clone せずに MC / FINS のシミュレーション環境を構築できます。

これらのパッケージはリリース時に `dotnet pack` で生成され、`NUGET_API_KEY` シークレットが
設定されている場合は nuget.org へ自動公開されます。まだ nuget.org に掲載されていない場合は、
手元で `dotnet pack PLCUnifiedSimulator.sln -c Release -o ./nuget` として生成し、ローカル
フィード（`dotnet add package <id> --source ./nuget`）から参照できます。

### ソースからビルド

```bash
git clone https://github.com/n-arc-studio/plc-unified-simulator.git
cd plc-unified-simulator
dotnet build
dotnet run --project src/PLCUnifiedSimulator.Console
```

## テストカバレッジ

### 包括的テストスイート（277 テスト）
- **単体テスト**: プロトコル接続・切断、データ読み書き、引数検証、エラーハンドリング
- **TCP/UDP通信テスト**: フレーム境界・分割受信、タイムアウト、キャンセル
- **拡張デバイステスト**: 機種別デバイス対応検証、未サポートデバイスの例外処理
- **往復統合テスト**（[#26](https://github.com/n-arc-studio/plc-unified-simulator/issues/26)）: クライアント↔シミュレータを実際に通信させた読み書き（MC バイナリ/ASCII・FINS、TCP/UDP、ビット独立性、複数同時接続、再接続、PLCエラーコード、タイムアウト）
- **GUI テスト**: ViewModel ロジックの単体テスト（[#15](https://github.com/n-arc-studio/plc-unified-simulator/issues/15)）と、Avalonia.Headless によるウィンドウ起動 / ViewLocator 解決テスト（[#42](https://github.com/n-arc-studio/plc-unified-simulator/issues/42)）
- **並行処理テスト**: マルチスレッド環境での動作確認

### テスト実行
```bash
# 全テスト実行
dotnet test

# 詳細出力付きテスト実行
dotnet test --verbosity normal

# カバレッジレポート生成
dotnet test --collect:"XPlat Code Coverage"
```

## 開発環境要件

- .NET 8.0 SDK
- Visual Studio 2022 または Visual Studio Code
- C# 拡張機能
- xUnit テストランナー（テスト実行用）

## CI/CD

このプロジェクトは GitHub Actions を使用した CI/CD パイプラインを実装しています：

- **継続的インテグレーション**: プッシュ・プルリクエスト時の自動テスト実行
- **マルチプラットフォームテスト**: Ubuntu、Windows での動作確認
- **コードカバレッジ**: Codecov による自動カバレッジレポート
- **自動リリース**: タグ作成時の自動バイナリビルド・配布
- **依存関係管理**: Dependabot による自動アップデート

## ライセンス

このプロジェクトはMITライセンスの下で公開されています。

## 貢献

プルリクエストやイシューの報告を歓迎します。開発に参加される場合は、以下の手順に従ってください：

1. このリポジトリをフォーク
2. フィーチャーブランチを作成 (`git checkout -b feature/AmazingFeature`)
3. 変更をコミット (`git commit -m 'Add some AmazingFeature'`)
4. ブランチにプッシュ (`git push origin feature/AmazingFeature`)
5. プルリクエストを開く

## 最新の更新情報

### v2.4 Material Design 3.0 カラーシステム & レスポンシブ対応（最新版）
- ✅ **Material 3 テーマ**: Avalonia Fluent テーマをベースに Material Design 3.0 のカラートークンを適用
- ✅ **レスポンシブ対応**: タブレット・デスクトップ・小画面に最適化
- ✅ **アクセシビリティ向上**: 直感的なボタン・カード・タイポグラフィ
- ✅ **ホバーエフェクト**: インタラクティブな操作フィードバック

### v2.3 GUI機能拡充
- ✅ **GUIアプリケーション**: Avaloniaベースクロスプラットフォーム対応
- ✅ **完全機能パリティ**: Console機能をすべてGUIで利用可能
- ✅ **タブ型インターフェース**: シミュレータ管理・テストデータ・設定・ログ

### v2.2 品質向上・保守性強化
- ✅ **リポジトリ整理**: 不要ファイル削除、.gitignore最適化
- ✅ **ビルド品質向上**: 警告除去、クリーンコンパイル実現
- ✅ **ドキュメント改善**: DocFX APIドキュメント生成
- ✅ **CI/CD最適化**: マルチプラットフォームテスト強化

### v2.1 新機能（UDP通信・拡張デバイス対応）
- ✅ **拡張デバイス対応**: 三菱MCプロトコル28デバイス完全対応
- ✅ **機種別サポート**: Q/L/iQ-R、FX5U、QnA、A、FXシリーズ個別最適化
- ✅ **UDP通信サポート**: 高速・低遅延通信の実現
- ✅ **デュアルプロトコル**: TCP/UDP同時動作による柔軟な構成
- ✅ **エラーハンドリング強化**: 未サポートデバイス適切例外処理
- ✅ **テストスイート大幅拡充**: 181テストケース完全カバレッジ
- ✅ **デバイス検証機能**: 事前チェック・サポート一覧取得API

### v2.0 基盤機能
- ✅ **非同期API拡張**: ConnectUdpAsync、StartUdpAsync、StartBothAsyncメソッド
- ✅ **パフォーマンス向上**: 並行処理とメモリ効率の最適化

### ロードマップ
- ⏳ WebSocket通信サポート
- ✅ **REST APIインターフェース**（ASP.NET Core Minimal API、`PLCUnifiedSimulator.Hosting`）
- ✅ **設定ファイルによる動的構成**（`simulator.json` + `--config`）
- ✅ **GUI クライアントモード**（実 PLC / シミュレータへ TCP 接続し読み書き・継続監視、[#25](https://github.com/n-arc-studio/plc-unified-simulator/issues/25)）
- ⏳ ログ記録・モニタリング機能強化
- ⏳ GUIテーマ設定・カスタマイゼーション

### 対応予定のないプロトコル

本シミュレータは国内現場で主流な三菱MC・オムロンFINSに注力するため、
以下のプロトコルは**当面対応予定がありません**。

| プロトコル | 対象ベンダ | 方針 | 理由 |
| --- | --- | --- | --- |
| S7comm | Siemens | 対応予定なし | 公式仕様がなくリバースエンジニアリング由来。実機／PLCSIMでの検証環境が無く、シミュレータの正しさを担保できない。新機種（S7-1200/1500）は OPC UA が正攻法。 |
| EtherNet/IP（CIP） | Rockwell Automation | 対応予定なし | 北米で支配的だが国内需要が薄い。CIP はオブジェクト指向で複雑かつ実装コストが高い。新機種は OPC UA サーバ内蔵が進行中。 |

Siemens・Rockwell 製 PLC に接続したい場合は、本リポジトリの OPC UA サーバを介してください。
OPC UA サーバは [#47](https://github.com/n-arc-studio/plc-unified-simulator/issues/47) で実装済みで、
`src/PLCUnifiedSimulator.OpcUaServer`（または Docker イメージ）を起動すると、シミュレータの全デバイスが
OPC UA アドレス空間として公開され、標準的な OPC UA クライアントから読み書きできます。
方針転換により対応が必要になった場合は、該当 issue（[#49](https://github.com/n-arc-studio/plc-unified-simulator/issues/49) / [#50](https://github.com/n-arc-studio/plc-unified-simulator/issues/50)）を再開してください。

## 注意事項

- このシミュレータは開発・テスト目的で作成されており、実際の産業用途での使用には十分な検証が必要です
- 実際のPLCとの互換性については、各メーカーの仕様書を参照してください
- 認証・認可・TLS 等のセキュリティ機能は**未実装**です。信頼できる閉域ネットワーク内での開発・テスト用途に限って使用してください
- UDP通信使用時は、ネットワーク環境でのパケット損失を考慮した実装を推奨します