using FFXIVClientStructs.FFXIV.Client.Game.UI;
using Lumina.Excel.Sheets;
using TirelessDuty.Core;

namespace TirelessDuty.Game;

/// <summary>Every duty and roulette of the Duty Finder that can be played here.</summary>
internal sealed class Catalog
{
    private const byte InstanceContentLink = 1;

    private readonly Dictionary<uint, DutyInfo> duties = [];
    private readonly Dictionary<uint, uint> instances = [];
    private readonly Dictionary<byte, RouletteInfo> roulettes = [];

    public Catalog()
    {
        var supported = Svc.Data.GetExcelSheet<DawnContent>().Select(x => x.Content.RowId).ToHashSet();
        foreach (var row in Svc.Data.GetExcelSheet<ContentFinderCondition>())
        {
            var name = row.Name.ExtractText();
            if (row.TerritoryType.RowId == 0 || name.Length == 0 || row.PvP || row.ContentLinkType != InstanceContentLink || !row.IsInDutyFinder)
                continue;

            var members = row.ContentMemberType.Value;
            var parties = Math.Max((int)members.PartyCount, 1);
            var kind = row.ContentType.RowId switch
            {
                2 => DutyKind.Dungeon,
                3 => DutyKind.Guildhest,
                4 => DutyKind.Trial,
                5 or 28 => parties > 1 ? DutyKind.AllianceRaid : DutyKind.Raid,
                37 => DutyKind.AllianceRaid,
                _ => DutyKind.Other,
            };
            if (kind == DutyKind.Other)
                continue;

            this.instances[row.RowId] = row.Content.RowId;
            this.duties[row.RowId] = new DutyInfo(row.RowId, row.TerritoryType.RowId, char.ToUpperInvariant(name[0]) + name[1..], kind)
            {
                RequiredLevel = row.ClassJobLevelRequired,
                RequiredItemLevel = row.ItemLevelRequired,
                PartySize = Math.Max((int)members.MembersPerParty, 1),
                Parties = parties,
                Tanks = members.TanksPerParty,
                Healers = members.HealersPerParty,
                HasSupport = supported.Contains(row.RowId),
                IsHighEnd = row.HighEndDuty || row.ContentType.RowId is 28 or 37,
                AllowsUnrestricted = row.AllowUndersized,
                Order = row.SortKey,
            };
        }

        foreach (var row in Svc.Data.GetExcelSheet<Lumina.Excel.Sheets.ContentRoulette>())
        {
            var name = row.Name.ExtractText();
            if (row.RowId is 0 or > byte.MaxValue || name.Length == 0 || !row.IsInDutyFinder || row.IsPvP || row.IsGoldSaucer)
                continue;

            var members = row.ContentMemberType.Value;
            this.roulettes[(byte)row.RowId] = new RouletteInfo((byte)row.RowId, name)
            {
                RequiredLevel = row.RequiredLevel,
                RequiredItemLevel = row.ItemLevelRequired,
                PartySize = Math.Max((int)members.MembersPerParty, 1),
                Tanks = members.TanksPerParty,
                Healers = members.HealersPerParty,
                Order = row.SortKey,
            };
        }

        this.Duties = [.. this.duties.Values.OrderBy(x => x.Kind).ThenBy(x => x.RequiredLevel).ThenBy(x => x.Order)];
        this.Roulettes = [.. this.roulettes.Values.OrderBy(x => x.Order)];
    }

    public IReadOnlyList<DutyInfo> Duties { get; }

    public IReadOnlyList<RouletteInfo> Roulettes { get; }

    public DutyInfo? Duty(uint id) => this.duties.GetValueOrDefault(id);

    public DutyInfo? DutyIn(uint territory) => this.Duties.FirstOrDefault(x => x.TerritoryId == territory);

    public RouletteInfo? Roulette(uint id) => id <= byte.MaxValue ? this.roulettes.GetValueOrDefault((byte)id) : null;

    public string Name(PlanEntry entry) => (entry.IsRoulette ? this.Roulette(entry.Id)?.Name : this.Duty(entry.Id)?.Name) ?? "Unknown duty";

    public bool IsUnlocked(DutyInfo duty) => UIState.IsInstanceContentUnlocked(this.instances[duty.Id]);

    /// <summary>Why this can't be queued for now, or null.</summary>
    public string? FindProblem(PlanEntry entry)
    {
        if (!Player.IsLoggedIn)
            return "You aren't logged in.";
        if (entry.IsRoulette)
            return this.Roulette(entry.Id) is { } roulette ? QueueRules.FindProblem(roulette, Player.Facts(true)) : "This roulette doesn't exist anymore.";
        return this.Duty(entry.Id) is { } duty ? QueueRules.FindProblem(duty, entry.Mode, Player.Facts(this.IsUnlocked(duty))) : "This duty doesn't exist anymore.";
    }

    public static unsafe bool HasBonus(byte roulette) => FFXIVClientStructs.FFXIV.Client.Game.UI.InstanceContent.Instance()->IsRouletteIncomplete(roulette);
}
