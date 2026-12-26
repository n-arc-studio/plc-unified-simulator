import { L, type LText } from '../i18n/locale-context'

/** 表セルは二言語ペアでも素の文字列（コード・ポート番号など言語非依存の値）でも書ける */
export type ManualCell = LText | string

export type ManualBlock =
  | { kind: 'p'; text: LText }
  | { kind: 'h3'; text: LText }
  | { kind: 'ul'; items: LText[] }
  | { kind: 'ol'; items: LText[] }
  | { kind: 'code'; text: string }
  | { kind: 'note'; text: LText }
  | { kind: 'table'; head: ManualCell[]; rows: ManualCell[][] }

export interface ManualSection {
  id: string
  icon: string
  title: LText
  blocks: ManualBlock[]
}

/** 説明書の最終更新日（表示用） */
export const manualUpdatedAt = '2026-12-26'

export const manualSections: ManualSection[] = [
  {
    id: 'overview',
    icon: '◈',
    title: L('はじめに', 'Overview'),
    blocks: [
      {
        kind: 'p',
        text: L(
          'PLC Unified Simulator は、実機なしで PLC 通信を検証するための統合シミュレータです。三菱 Q / iQ シリーズ（MC プロトコル）とオムロン CS / CJ / CP / NJ / NX シリーズ（FINS プロトコル）を同一のアプリから起動・操作できます。',
          'PLC Unified Simulator lets you validate PLC communication without real hardware. It runs Mitsubishi Q / iQ series (MC protocol) and Omron CS / CJ / CP / NJ / NX series (FINS protocol) simulators from a single application.',
        ),
      },
      {
        kind: 'p',
        text: L(
          'この画面は PLCUnifiedSimulator.Web が配信する SPA です。REST API で起動・停止・デバイス読み書きを行い、SignalR によりログと稼働統計をリアルタイムに受け取ります。バックエンドは既定で http://localhost:5080 で待ち受けます。',
          'This screen is a SPA served by PLCUnifiedSimulator.Web. It starts and stops simulators and reads or writes devices over the REST API, and receives logs and runtime statistics in real time over SignalR. The backend listens on http://localhost:5080 by default.',
        ),
      },
      {
        kind: 'table',
        head: [L('プロトコル', 'Protocol'), L('ベンダ', 'Vendor'), L('対象シリーズ', 'Series'), L('既定ポート', 'Default port'), L('状態', 'Status')],
        rows: [
          [L('MC プロトコル', 'MC protocol'), L('三菱電機', 'Mitsubishi Electric'), 'Q / iQ-R / iQ-F (FX5)', '5000', L('対応済み', 'Supported')],
          [L('FINS', 'FINS'), L('オムロン', 'OMRON'), 'CS / CJ / CP / NJ / NX', '9600', L('対応済み', 'Supported')],
          ['Host Link', L('キーエンス', 'KEYENCE'), 'KV / KV-Nano', '5100', L('対応済み', 'Supported')],
          ['Modbus TCP', 'Open', L('TCP Slave', 'TCP Slave'), '502', L('対応済み', 'Supported')],
          ['OPC UA', 'Open', L('Server', 'Server'), '4840', L('計画中', 'Planned')],
        ],
      },
      {
        kind: 'note',
        text: L(
          'MC プロトコルは 3E / 4E フレームの binary・ASCII 両方に対応し、TCP と UDP の両方を使えます。',
          'The MC protocol supports both 3E and 4E frames in binary and ASCII, over TCP and UDP.',
        ),
      },
    ],
  },

  {
    id: 'quickstart',
    icon: '▶',
    title: L('起動方法', 'Getting Started'),
    blocks: [
      {
        kind: 'h3',
        text: L('シミュレータを起動する', 'Start a simulator'),
      },
      {
        kind: 'p',
        text: L('シミュレータを起動する最も簡単な方法はコンソール版です。', 'The simplest way to start a simulator is the console app.'),
      },
      {
        kind: 'code',
        text: [
          '# 三菱 MC シミュレータ（既定ポート 5000）',
          'dotnet run --project src/PLCUnifiedSimulator.Console -- mitsubishi',
          '',
          '# ポートとシリーズを指定',
          'dotnet run --project src/PLCUnifiedSimulator.Console -- mitsubishi --series FX5U_CPU_Binary --port 5002',
          '',
          '# オムロン FINS シミュレータ（既定ポート 9600）',
          'dotnet run --project src/PLCUnifiedSimulator.Console -- omron --port 9601',
        ].join('\n'),
      },
      {
        kind: 'p',
        text: L('起動を止めたいときは Ctrl+C を押します。終了時にデバイス値のスナップショットを出すこともできます。', 'Press Ctrl+C to stop. You can also dump a snapshot of all device values on shutdown.'),
      },
      {
        kind: 'code',
        text: 'dotnet run --project src/PLCUnifiedSimulator.Console -- mitsubishi --snapshot-out out/snapshot-{timestamp}.json',
      },
      {
        kind: 'p',
        text: L('このフロントエンド（モックアップ）を起動するには:', 'To start this frontend (the mockup):'),
      },
      {
        kind: 'code',
        text: 'cd frontend\nnpm install\nnpm run dev   # http://localhost:5173',
      },
      {
        kind: 'note',
        text: L(
          '実装版では vite.config.ts のプロキシ経由で .NET バックエンド（既定で http://localhost:5080）に接続する予定です。',
          'In the real implementation, the frontend talks to the .NET backend (http://localhost:5080 by default) through the proxy defined in vite.config.ts.',
        ),
      },
    ],
  },

  {
    id: 'dashboard',
    icon: '◧',
    title: L('ダッシュボード', 'Dashboard'),
    blocks: [
      {
        kind: 'p',
        text: L('ダッシュボードはシステム全体の状態を一度に把握するための画面です。', 'The dashboard gives you a single view of the whole system.'),
      },
      {
        kind: 'ul',
        items: [
          L('System Status — 起動中のシミュレータがあるか', 'System Status — whether any simulator is running'),
          L('Active Simulators — 起動中 / 設定済みの台数', 'Active Simulators — running / configured count'),
          L('Connections — クライアント接続数の合計', 'Connections — total client connections'),
          L('Comm Errors — 直近 1 時間の通信エラー数', 'Comm Errors — communication errors in the last hour'),
        ],
      },
      { kind: 'h3', text: L('シミュレータの起動と停止', 'Starting and stopping simulators') },
      {
        kind: 'p',
        text: L('Running Simulators テーブルでは、各行の「開始 / 停止」で個々のシミュレータを操作できます。「全開始」「全停止」はまとめて操作します。全停止は取り消しできないため確認ダイアログを表示します。', 'In the Running Simulators table, use Start / Stop on each row to control one simulator. Start All and Stop All act on every simulator at once. Because Stop All is disruptive, it asks for confirmation first.'),
      },
      {
        kind: 'p',
        text: L('「＋ 新規」を押すと新規シミュレータ作成ダイアログが開きます。プロトコルを選ぶと、そのプロトコルで利用可能なシリーズと既定ポートが自動的に反映されます。', 'Press ＋ New to open the new-simulator dialog. Choosing a protocol automatically fills in the available series and default port.'),
      },
      {
        kind: 'p',
        text: L('Available Simulators は設定画面で有効化したプロトコルモジュールだけが表示されます。無効なモジュールはボタンがグレーアウトし「設定で有効化が必要」と表示されます。', 'Available Simulators lists only the protocol modules enabled in Settings. Disabled modules show a greyed-out button labelled "Enable in Settings".'),
      },
      {
        kind: 'p',
        text: L('Device Monitor ではアドレスでの絞り込みと、監視デバイス行の追加ができます。入力欄にアドレス（例: D200）を入れて Enter を押すか「追加」ボタンを押してください。既に監視中のアドレスは警告が出ます。', 'In Device Monitor you can filter by address and add monitored devices. Type an address (for example D200) and press Enter or Add. Adding an address that is already monitored shows a warning.'),
      },
      {
        kind: 'p',
        text: L('Scenario (JSON) はデバイス初期値やタイマ設定をまとめて定義する JSON です。「読み込み」で適用、「保存」で書き出します。スナップショット保存先はコンソールの --snapshot-out に対応します。', 'Scenario (JSON) defines device initial values and timers in one file. Load applies it, Save writes it out. The snapshot output path maps to the console --snapshot-out option.'),
      },
    ],
  },

  {
    id: 'logs',
    icon: '☰',
    title: L('ログ', 'Logs'),
    blocks: [
      {
        kind: 'p',
        text: L('ログ画面ではアプリ内部の出来事をレベル別に確認できます。レベルは ERROR / WARN / INFO / DEBUG の 4 種です。', 'The Logs screen shows internal events grouped by level: ERROR / WARN / INFO / DEBUG.'),
      },
      {
        kind: 'ul',
        items: [
          L('上部のレベルカードをクリックすると、そのレベルの表示・非表示を切り替えられます（複数選択可）。', 'Click a level card at the top to show or hide that level (multiple levels can be active).'),
          L('検索欄でキーワードまたはソース名による絞り込みができます。', 'Use the search box to filter by keyword or source name.'),
          L('「スクロール停止」を有効にすると、新しいログが溜まっても表示位置が動きません。', 'Turn on Freeze scroll to keep the view still while new entries keep arriving.'),
          L('CSV ボタンで現在の表示件数を CSV に書き出せます。', 'The CSV button exports the number of rows currently shown.'),
          L('クリアは保持中のログをすべて削除します。確認ダイアログで確定する必要があります。', 'Clear deletes every retained log entry and must be confirmed in a dialog.'),
        ],
      },
      {
        kind: 'p',
        text: L('行をクリックすると詳細パネルが展開され、ID・ソース・レベルと全文を確認できます。もう一度クリックすると閉じます。', 'Click a row to expand a detail panel with the ID, source, level and the full message. Click again to collapse it.'),
      },
    ],
  },

  {
    id: 'client',
    icon: '⇄',
    title: L('クライアント', 'Client'),
    blocks: [
      {
        kind: 'p',
        text: L('クライアント画面は、実 PLC や起動中のシミュレータへ TCP/UDP で接続してデバイスの読み書きをする画面です。', 'The Client screen connects over TCP/UDP to a real PLC or a running simulator and reads or writes devices.'),
      },
      {
        kind: 'p',
        text: L('接続ボタンを押すと接続試行が始まり、試行中はスピナーと「接続中…」が表示されます。未接続の間は読込・書込・監視ボタンは無効になり、「接続後に利用できます」と案内が出ます。', 'Pressing Connect starts a connection attempt; while it runs you see a spinner and "Connecting…". While disconnected, the Read, Write and monitor buttons are disabled and a hint says they become available after connecting.'),
      },
      {
        kind: 'table',
        head: [L('項目', 'Field'), L('説明', 'Description')],
        rows: [
          [L('種別 / 番号', 'Type / Number'), L('デバイス種別（D, M, W など）と番号を分けて入力します。', 'Enter the device type (D, M, W, ...) and its number separately.')],
          [L('語数', 'Word count'), L('連続して読み書きする語（ワード）数。', 'Number of consecutive words to read or write.')],
          [L('読込フォーマット', 'Read format'), L('short / ushort / int / float / bool / hex から選択します。', 'Choose from short / ushort / int / float / bool / hex.')],
          [L('書込値', 'Value to write'), L('10 進数、0x 付き 16 進数、true / false が使えます。', 'Accepts decimal, 0x-prefixed hex, or true / false.')],
        ],
      },
      {
        kind: 'p',
        text: L('Supported Devices は、選択中のシリーズが扱うデバイス種別とプロトコルコードの一覧です。コンソールの list-devices コマンドと同じ情報を見られます。', 'Supported Devices lists the device types handled by the selected series and their protocol codes — the same information as the console list-devices command.'),
      },
      {
        kind: 'p',
        text: L('Continuous Monitoring では、監視に追加したデバイスの値とトレンドを一定間隔で追跡します。間隔はミリ秒で指定します。', 'Continuous Monitoring tracks the values and trend of devices you added, at the interval you set in milliseconds.'),
      },
    ],
  },

  {
    id: 'cli',
    icon: '❯',
    title: L('CLI / コンソール', 'CLI & Console'),
    blocks: [
      {
        kind: 'p',
        text: L('CLI / 設定ファイル画面では、コンソール版のコマンドを GUI から組み立てて実行できます。生成されたコマンドラインはそのままスクリプトや CI で再利用できます。', 'The CLI / Config screen builds and runs console commands from the GUI. The generated command line can be reused as-is in scripts or CI.'),
      },
      {
        kind: 'table',
        head: [L('コマンド', 'Command'), L('種類', 'Kind'), L('説明', 'Description')],
        rows: [
          ['mitsubishi', L('シミュレータ', 'Simulator'), L('三菱 MC プロトコル シミュレータを起動', 'Start the Mitsubishi MC protocol simulator')],
          ['omron', L('シミュレータ', 'Simulator'), L('オムロン FINS プロトコル シミュレータを起動', 'Start the Omron FINS protocol simulator')],
          ['--config <path>', L('シミュレータ', 'Simulator'), L('JSON 設定から複数シミュレータと REST API をヘッドレス起動', 'Start multiple simulators and the REST API headlessly from a JSON config')],
          ['read', L('クライアント', 'Client'), L('デバイス値の読み取り', 'Read a device value')],
          ['write', L('クライアント', 'Client'), L('デバイス値の書き込み', 'Write a device value')],
          ['list-devices', L('クライアント', 'Client'), L('プロトコル / シリーズが扱うデバイスを一覧表示', 'List devices supported by a protocol / series')],
          ['status', L('クライアント', 'Client'), L('シミュレータが起動しているか確認', 'Check whether a simulator is listening')],
        ],
      },
      {
        kind: 'table',
        head: [L('オプション', 'Option'), L('説明', 'Description')],
        rows: [
          ['--protocol <p>', 'mitsubishi (default) | omron'],
          ['--series <s>', L('三菱シリーズ（既定: QJ71E71_Binary_Station1）', 'Mitsubishi series (default: QJ71E71_Binary_Station1)')],
          ['--address <a>', L('デバイスアドレス（例: D100, DM100, M100）', 'Device address, e.g. D100, DM100, M100')],
          ['--value <v>', L('書き込む値（10進 / 0x 16進 / true / false）', 'Value to write (decimal / 0x hex / true / false)')],
          ['--format <f>', L('読込形式: short (default) | ushort | int | float | bool | hex', 'Read format: short (default) | ushort | int | float | bool | hex')],
          ['--host <ip>', L('接続先ホスト（既定: 127.0.0.1）', 'Target host (default: 127.0.0.1)')],
          ['--port <port>', L('接続先ポート（既定: プロトコル既定値）', 'Target port (default: protocol default)')],
          ['--udp', L('UDP トランスポートを使用', 'Use UDP transport')],
          ['--json', L('機械可読な JSON 出力', 'Machine-readable JSON output')],
          ['--scenario <path>', L('JSON シナリオからデバイス初期値を読み込み', 'Load device initial values from a JSON scenario')],
          ['--snapshot-out <path>', L('終了時に全デバイス値のスナップショットを保存', 'Save a snapshot of all device values on shutdown')],
        ],
      },
      {
        kind: 'p',
        text: L('終了コードはスクリプトからの成否判定に使えます。', 'Exit codes let scripts decide success or failure.'),
      },
      {
        kind: 'table',
        head: [L('コード', 'Code'), L('意味', 'Meaning')],
        rows: [
          ['0', L('成功', 'Success')],
          ['1', L('失敗（到達不可 / PLCエラー）', 'Failure (unreachable / PLC error)')],
          ['2', L('エラー（引数不正）', 'Error (invalid arguments)')],
        ],
      },
      {
        kind: 'code',
        text: [
          'PLCUnifiedSimulator.Console mitsubishi --port 5001',
          'PLCUnifiedSimulator.Console mitsubishi --series FX5U_CPU_Binary --port 5002',
          'PLCUnifiedSimulator.Console omron --port 9601',
          'PLCUnifiedSimulator.Console mitsubishi --scenario examples/scenario-timer.json',
          '',
          '# 起動中のシミュレータに対するクライアントコマンド',
          'PLCUnifiedSimulator.Console write --protocol mitsubishi --address D100 --value 1234',
          'PLCUnifiedSimulator.Console read  --protocol mitsubishi --address D100 --json',
          'PLCUnifiedSimulator.Console list-devices --protocol mitsubishi --series QJ71E71_Binary_Station1',
          'PLCUnifiedSimulator.Console status --protocol omron --port 9600',
        ].join('\n'),
      },
      {
        kind: 'p',
        text: L('REST API を有効にすると、外部ツールからシミュレータを制御できます。', 'Enabling the REST API lets external tools control the simulators.'),
      },
      {
        kind: 'table',
        head: [L('Method', 'Method'), L('Path', 'Path'), L('説明', 'Description')],
        rows: [
          ['GET', '/api/simulators', L('起動中のシミュレータ一覧', 'List running simulators')],
          ['POST', '/api/simulators', L('シミュレータ起動', 'Start a simulator')],
          ['DELETE', '/api/simulators/{id}', L('シミュレータ停止', 'Stop a simulator')],
          ['GET', '/api/devices/{id}/{type}/{address}', L('デバイス値読み取り', 'Read a device value')],
          ['PUT', '/api/devices/{id}/{type}/{address}', L('デバイス値設定', 'Set a device value')],
          ['GET', '/api/scenarios', L('適用中シナリオ一覧', 'List applied scenarios')],
          ['POST', '/api/scenarios', L('シナリオ読込・適用', 'Load and apply a scenario')],
        ],
      },
    ],
  },

  {
    id: 'settings',
    icon: '⚙',
    title: L('設定', 'Settings'),
    blocks: [
      {
        kind: 'p',
        text: L('設定画面では表示言語、プロトコルモジュールの有効 / 無効、ランタイム動作、バックエンド接続先をまとめて管理します。', 'Settings holds the display language, protocol module switches, runtime behaviour and backend endpoints.'),
      },
      {
        kind: 'ul',
        items: [
          L('表示設定 — UI の表示言語を切り替えます。選択はブラウザに保存され、リロード後も維持されます。', 'Appearance — switch the UI language. The choice is stored in your browser and survives reloads.'),
          L('Protocol Modules — ON にしたモジュールだけがダッシュボードの「Available Simulators」に表示されます。', 'Protocol Modules — only modules switched ON appear under "Available Simulators" on the dashboard.'),
          L('Runtime — 自動更新の有無、更新間隔、ログのリングバッファ上限、起動時の状態復元を指定します。', 'Runtime — auto refresh on/off, refresh interval, log ring-buffer limit, and state restore on startup.'),
          L('Backend Endpoint — REST API と WebSocket の URL。モックアップでは使用されません。', 'Backend Endpoint — REST API and WebSocket URLs. Not used by the mockup.'),
        ],
      },
      {
        kind: 'note',
        text: L('「リセット」で初期値に戻し、「設定を保存」で確定します。', 'Use Reset to return to defaults and Save Settings to apply.'),
      },
    ],
  },

  {
    id: 'language',
    icon: '🌐',
    title: L('言語の切り替え', 'Switching Language'),
    blocks: [
      {
        kind: 'p',
        text: L('UI は日本語と英語に対応しています。切り替え方法は 2 つあります。', 'The UI supports Japanese and English. There are two ways to switch.'),
      },
      {
        kind: 'ol',
        items: [
          L('ヘッダー右側の言語ボタン（地球儀アイコン）をクリックし、一覧から言語を選びます。', 'Click the language button at the right of the header (globe icon) and pick a language from the menu.'),
          L('設定画面の「表示設定 / Appearance」から言語を選びます。', 'Or pick a language under "Appearance" on the Settings screen.'),
        ],
      },
      {
        kind: 'ul',
        items: [
          L('初回表示時はブラウザの言語設定（navigator.language）を見て、日本語以外なら英語で開きます。', 'On first load the app reads your browser language (navigator.language) and opens in English if it is not Japanese.'),
          L('選択した言語はブラウザの localStorage に保存され、次回起動時も同じ言語で開きます。', 'Your choice is saved in localStorage, so the app reopens in the same language next time.'),
          L('ページ上部の <html lang> 属性も連動して変わるため、スクリーンリーダーや翻訳ツールが正しい言語を認識します。', 'The page <html lang> attribute changes with it, so screen readers and translation tools detect the right language.'),
          L('言語を変えるとヘッダー、ナビゲーション、表の見出し、ボタン、ツールチップ、トースト通知、説明書がすべて切り替わります。機種名や D100 などのデバイスアドレスはそのままです。', 'Switching language changes the header, navigation, table headings, buttons, tooltips, toast notifications and this manual. Model names and device addresses such as D100 stay as they are.'),
        ],
      },
    ],
  },

  {
    id: 'shortcuts',
    icon: '⌨',
    title: L('キーボード操作', 'Keyboard Operation'),
    blocks: [
      {
        kind: 'table',
        head: [L('キー', 'Key'), L('動作', 'Action')],
        rows: [
          ['Tab / Shift+Tab', L('ボタン・入力欄・表の行を順に移動', 'Move through buttons, inputs and table rows')],
          ['Enter', L('ダイアログの確定、アドレス入力欄での「追加」実行', 'Confirm a dialog, or run "Add" in the address input')],
          ['Esc', L('モーダルダイアログや言語メニュー、確認ダイアログを閉じる', 'Close modal dialogs, the language menu and confirm dialogs')],
          ['Space', L('チェックボックスの切り替え、ボタン実行', 'Toggle checkboxes and activate buttons')],
        ],
      },
      {
        kind: 'p',
        text: L('ページ読み込み直後は「本体へスキップ」リンクが表示されます。Tab を 1 回押すと現れ、Enter でナビゲーションを飛ばして本文へ移動できます。', 'Right after the page loads, a "Skip to main content" link is available. Press Tab once to reveal it and Enter to jump past the navigation into the main content.'),
      },
      {
        kind: 'p',
        text: L('狭い画面ではナビゲーションがドロワーになります。ヘッダー左の ☰ ボタンで開き、項目を選ぶと自動的に閉じます。', 'On narrow screens the navigation becomes a drawer. Open it with the ☰ button at the left of the header; it closes automatically once you pick an item.'),
      },
    ],
  },

  {
    id: 'troubleshooting',
    icon: '⚠',
    title: L('トラブルシューティング', 'Troubleshooting'),
    blocks: [
      {
        kind: 'table',
        head: [L('症状', 'Symptom'), L('考えられる原因', 'Likely cause'), L('対処', 'What to do')],
        rows: [
          [
            L('シミュレータが起動しない', 'Simulator fails to start'),
            L('ポートが既に使用中', 'Port already in use'),
            L('別のポートに変える（例: --port 5001）。ログに「ポート 5000 が使用中のため起動できませんでした」と出ます。', 'Use a different port (e.g. --port 5001). The log shows "Failed to start, port 5000 is already in use".'),
          ],
          [
            L('クライアントが接続できない', 'Client cannot connect'),
            L('シミュレータが起動していない / ホスト・ポート違い', 'Simulator not running, or wrong host/port'),
            L('status コマンドで疎通確認し、ホストとポート、TCP/UDP の設定を見直す。', 'Check reachability with the status command, then re-check host, port and the TCP/UDP setting.'),
          ],
          [
            L('読んだ値が想定と違う', 'Read value looks wrong'),
            L('読込フォーマットの不一致', 'Read format mismatch'),
            L('float を short で読むと別値になります。--format をデータの型に合わせる。', 'Reading a float as short gives a different number. Match --format to the data type.'),
          ],
          [
            L('exit 2 が返る', 'Exit code 2 returned'),
            L('引数が不正', 'Invalid arguments'),
            L('--help でusage を確認し、シリーズ名とアドレス書式（D100 / DM100 / M100）を確かめる。', 'Run --help for usage, and verify the series name and address format (D100 / DM100 / M100).'),
          ],
          [
            L('ログが流れ続けて見られない', 'Logs keep scrolling'),
            L('自動スクロール', 'Auto scroll'),
            L('ログ画面で「スクロール停止」を有効にする。', 'Turn on Freeze scroll on the Logs screen.'),
          ],
          [
            L('UI の言語が切り替わらない', 'UI language does not change'),
            L('ブラウザのストレート制限', 'Browser storage restrictions'),
            L('シークレットモード等では保存できない場合があります。表示自体はその場で切り替わります。', 'In private browsing the choice may not persist. The display itself still switches immediately.'),
          ],
        ],
      },
    ],
  },

  {
    id: 'glossary',
    icon: '📖',
    title: L('用語集', 'Glossary'),
    blocks: [
      {
        kind: 'table',
        head: [L('用語', 'Term'), L('意味', 'Meaning')],
        rows: [
          ['MC プロトコル / MC protocol', L('三菱電機の PLC と上位局が通信するためのプロトコル。3E / 4E フレームがある。', 'Mitsubishi Electric protocol for communication between a PLC and an upper station. Comes in 3E and 4E frames.')],
          ['FINS', L('オムロンの PLC 通信プロトコル。UDP と TCP がある。', 'OMRON PLC communication protocol, available over UDP and TCP.')],
          ['アクセス局 / Access station', L('MC プロトコルで通信相手を識別する番号。シリーズ名に Station1 などで表れる。', 'In MC protocol, the number identifying a communication partner, shown in series names as Station1 and so on.')],
          ['デバイス / Device', L('PLC のメモリ領域。D はデータレジスタ、M は内部リレーなど。', 'A memory area of the PLC, such as D for data registers or M for internal relays.')],
          ['語 / Word', L('16 ビット単位。32 ビット値は 2 語で扱う。', 'A 16-bit unit. A 32-bit value occupies 2 words.')],
          ['シナリオ / Scenario', L('デバイス初期値やタイマ動作をまとめた JSON ファイル。', 'A JSON file grouping device initial values and timer behaviour.')],
          ['スナップショット / Snapshot', L('終了時に書き出す全デバイス値の記録。', 'A record of all device values written out on shutdown.')],
          ['ヘッドレス / Headless', L('GUI なしでコンソールや設定ファイルのみから起動すること。', 'Running without a GUI, started only from the console or a config file.')],
        ],
      },
    ],
  },
]
