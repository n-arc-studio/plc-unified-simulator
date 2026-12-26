namespace PLCUnifiedSimulator.Protocols.Omron;

/// <summary>
/// FINS のメモリ領域（デバイス種別）1 つ分の定義 (#33)。
/// </summary>
/// <param name="Type">デバイス種別（アドレス表記の接頭辞。例: <c>DM</c>）</param>
/// <param name="Code">FINS フレームで使用するメモリ領域コード</param>
/// <param name="Name">領域の日本語名称</param>
/// <param name="IsWordArea">ワードアクセス可能な領域か（false のみビット専用）</param>
/// <param name="IsLegacyAlias">後方互換のための別名（新コードでは使用非推奨）</param>
public sealed record OmronMemoryArea(
    string Type,
    byte Code,
    string Name,
    bool IsWordArea,
    bool IsLegacyAlias = false);

/// <summary>
/// FINS が扱うメモリ領域の一覧 (#33)。
/// <see cref="OmronFINSProtocol"/> の読み書きと、GUI 向けデバイスカタログの両方が同じ表を参照する。
/// </summary>
public static class OmronDeviceCatalog
{
    private static readonly OmronMemoryArea[] AllAreas =
    {
        new("IO", 0xB0, "入出力リレー(チャネルI/O)", true),
        new("WR", 0xB1, "内部補助リレー", true),
        new("HR", 0xB2, "保持リレー", true),
        new("AR", 0xB3, "補助記憶リレー", true),
        new("TS", 0x09, "タイマアップフラグ", false),
        new("CS", 0x09, "カウンタアップフラグ", false),
        new("TN", 0x89, "タイマ現在値", true),
        new("CN", 0x89, "カウンタ現在値", true),
        new("DM", 0x82, "データメモリ", true),
        new("EM", 0x98, "拡張メモリ(カレント)", true),
        new("EB", 0xA0, "拡張メモリ(バンク指定)", true),
        new("TKB", 0x06, "タスクフラグ(ビット)", false),
        new("TKS", 0x46, "タスクフラグ(ステータス)", true),
        new("IR", 0xDC, "インデックスレジスタ", true),
        new("DR", 0xBC, "データレジスタ", true),

        // 後方互換性のための別名（旧 GUI・スクリプト対応）
        new("D", 0x82, "DM領域", true, IsLegacyAlias: true),
        new("C", 0x89, "CIO領域", true, IsLegacyAlias: true),
        new("W", 0x31, "WR領域", true, IsLegacyAlias: true),
        new("H", 0x32, "HR領域", true, IsLegacyAlias: true),
        new("A", 0x33, "AR領域", true, IsLegacyAlias: true),
        new("T", 0x09, "タイマ", false, IsLegacyAlias: true),
        new("CT", 0x09, "カウンタ", false, IsLegacyAlias: true),
    };

    private static readonly Dictionary<string, OmronMemoryArea> ByType =
        AllAreas.ToDictionary(static a => a.Type, StringComparer.OrdinalIgnoreCase);

    /// <summary>全メモリ領域（定義順）。</summary>
    public static IReadOnlyList<OmronMemoryArea> Areas => AllAreas;

    /// <summary>後方互換別名を除いた正規のメモリ領域。</summary>
    public static IReadOnlyList<OmronMemoryArea> CanonicalAreas =>
        AllAreas.Where(static a => !a.IsLegacyAlias).ToList();

    /// <summary>デバイス種別に対応する領域定義を取得する。</summary>
    /// <param name="deviceType">デバイス種別（大文字小文字は区別しない）</param>
    /// <param name="area">見つかった領域定義</param>
    /// <returns>定義が見つかった場合 true</returns>
    public static bool TryGet(string deviceType, out OmronMemoryArea area)
    {
        ArgumentNullException.ThrowIfNull(deviceType);
        return ByType.TryGetValue(deviceType.Trim(), out area!);
    }
}
