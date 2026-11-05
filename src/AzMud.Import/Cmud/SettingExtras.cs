using AzMud.Core.Model;

namespace AzMud.Import.Cmud;

/// <summary>
/// The original cMUD package row of one setting (and of each of its trigger states), kept only so that a package can be
/// written back byte for byte: the writer starts from the row and overlays the Core model, so columns and bits azMUD does
/// not understand (flag, state, unknown opt bits, userval, unknown options XML...) are preserved. Everything azMUD
/// understands lives in the Core model (first-class members and <see cref="SettingItem.Extensions"/>).
/// Stored in <see cref="CmudProfileData.Items"/> keyed by <see cref="SettingItem.Id"/>.
/// </summary>
public sealed class SettingExtras
{
    /// <summary>The original pkg row, exactly as stored.</summary>
    public CmudRow? PackageRow { get; set; }

    /// <summary>Rows of the additional trigger states, aligned with <see cref="Trigger.Conditions"/> by index (entries may be null).</summary>
    public List<SettingExtras?>? Conditions { get; set; }

    /// <summary>True when no row is kept.</summary>
    public bool IsEmpty => PackageRow is null && (Conditions is null || Conditions.All(c => c is null || c.IsEmpty));

    /// <summary>Gets (or creates) the extras for trigger state <paramref name="index"/> (0-based index into Conditions).</summary>
    public SettingExtras ForCondition(int index)
    {
        Conditions ??= new List<SettingExtras?>();
        while (Conditions.Count <= index) Conditions.Add(null);
        return Conditions[index] ??= new SettingExtras();
    }

    /// <summary>Gets the extras for a trigger state if present.</summary>
    public SettingExtras? GetCondition(int index) =>
        Conditions is not null && index < Conditions.Count ? Conditions[index] : null;

    /// <summary>Creates a deep copy.</summary>
    public SettingExtras Clone() => new()
    {
        PackageRow = PackageRow?.Clone(),
        Conditions = Conditions?.Select(x => x?.Clone()).ToList(),
    };
}
