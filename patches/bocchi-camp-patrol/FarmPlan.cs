using System.Numerics;

// South Horn, territory 1252. These are search centres, not pull positions.
// Check the actual ForayInfo, ownership and floor before every new pull.
public static partial class PartyAssist
{
    public static int DesiredLevel(int average, int partySize, int maximum)
    {
        if (average <= 0 || partySize is < 1 or > 8 || maximum < 1) return 0;
        int delta = partySize switch { 1 => 2, 2 => 3, 3 => 4, 4 => 5, 5 => 6, 6 => 7, 7 => 7, _ => 8 };
        return Math.Min(Math.Min(average, 20) + delta, Math.Min(maximum, 28));
    }

    public static Vector3 Centre(int rank, bool other) => rank switch
    {
        1 => other ? new(492,65,-676) : new(736,67,-700),
        2 => other ? new(821,82,-498) : new(640,79,-527),
        3 => other ? new(454,96,-472) : new(560,97,-340),
        4 => other ? new(763,96,-286) : new(582,89,-261),
        5 => other ? new(829,108,-181) : new(680,108,-20),
        6 => other ? new(275,0,-649) : new(-61,11,-603),
        7 => other ? new(269,0,-752) : new(-224,0,-579),
        8 => other ? new(-463,3,-688) : new(-359,3,-497),
        9 => other ? new(51,111,-332) : new(274,107,5),
        10 => other ? new(-326,94,305) : new(276,103,207),
        11 => other ? new(-242,99,-122) : new(-346,121,197),
        12 => other ? new(-433,100,-30) : new(-344,108,120),
        13 => other ? new(-838,53,186) : new(-714,65,155),
        14 => other ? new(7,67,577) : new(359,75,387),
        15 => other ? new(243,56,708) : new(270,56,612),
        16 => other ? new(369,70,557) : new(570,70,500),
        17 => other ? new(431,70,562) : new(601,70,575),
        18 => other ? new(-332,75,548) : new(-190,75,543),
        19 => other ? new(-503,74,413) : new(-410,75,458),
        20 => other ? new(765,120,84) : new(-437,75,700),
        21 => other ? new(758,120,279) : new(419,68,223),
        22 => other ? new(-639,3,-663) : new(-558,3,-665),
        23 => other ? new(-825,3,-680) : new(-723,3,-532),
        24 => other ? new(-856,69,-93) : new(-734,114,-68),
        25 => other ? new(-798,106,-311) : new(-733,116,-229),
        26 => other ? new(-488,107,710) : new(-525,107,612),
        27 => other ? new(-600,139,803) : new(-577,139,627),
        28 => other ? new(-716,171,794) : new(-676,171,640),
        _ => default
    };

    // Lower score wins. Any nearby party attacker outranks a fresh pull.
    // Share the leader's pick among attackers, then keep the living focus.
    public static float Rating(bool attacksUs, bool leaderPick, bool previous,
        bool occupied, bool eligible, float hp, float distance)
    {
        if (!attacksUs && (occupied || !eligible && !leaderPick)) return float.PositiveInfinity;
        return (attacksUs ? 0 : 10000) + (leaderPick ? 0 : 2000) + (previous ? 0 : 1000) +
            (attacksUs ? hp * 100 : 0) + distance;
    }
}
