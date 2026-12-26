# PLC Unified Simulator

## プロジェクト概要
C#で開発されたPLCシミュレータ。以下のPLCプロトコルに対応：
- 三菱Q・iQシリーズ（MC Protocol）
- オムロンFINS（FINS Protocol）

## 機能
- PLCデバイスの読み取り（Read）
- PLCデバイスの書き込み（Write）
- 複数プロトコル対応
- シミュレーション機能

## 開発進捗
- [x] プロジェクト要件の確認完了
- [x] プロジェクト構造のセットアップ完了
- [x] 基本クラス設計完了
- [x] プロトコル実装完了（三菱MC、オムロンFINS）
- [x] テスト実装完了
- [x] ドキュメント作成完了

## 技術スタック
- .NET 8.0
- C# 12
- TCP/UDP通信
- 非同期プログラミング

## プロジェクト構造
```
plc-unified-simulator/
├── src/
│   ├── PLCUnifiedSimulator.Core/                 # コアライブラリ（共通インターフェース/データ）
│   ├── PLCUnifiedSimulator.Protocols.Mitsubishi/ # 三菱 MC Protocol
│   ├── PLCUnifiedSimulator.Protocols.Omron/      # オムロン FINS Protocol
│   ├── PLCUnifiedSimulator.Simulators/           # シミュレータ実装
│   └── PLCUnifiedSimulator.Console/              # コンソール版（事実上のサンプル）
├── tests/
│   └── PLCUnifiedSimulator.Tests/                # xUnit テスト
├── frontend/                                     # React フロントエンド（Web GUI）
├── docs/                                         # DocFX 用ドキュメント
├── .github/                                      # ワークフロー / テンプレート
├── PLCUnifiedSimulator.sln
├── README.md
├── docfx.json
├── CodeCoverage.runsettings
└── Directory.Build.props
```