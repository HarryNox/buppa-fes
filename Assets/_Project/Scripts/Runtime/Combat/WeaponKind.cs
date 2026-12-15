namespace BuppaFes.Combat
{
    /// <summary>The five guns. The order is the index into <see cref="WeaponArsenal"/>'s weapon list.</summary>
    public enum WeaponKind
    {
        MachineGun = 0,
        Shotgun = 1,
        Rocket = 2,
        Laser = 3,
        Hanabi = 4,
    }

    public static class WeaponKinds
    {
        public const int Count = 5;

        /// <summary>Weapons that only come out of a weapon crate (everything but the starting gun).</summary>
        public static readonly WeaponKind[] CrateWeapons =
        {
            WeaponKind.Shotgun,
            WeaponKind.Rocket,
            WeaponKind.Laser,
            WeaponKind.Hanabi,
        };

        /// <summary>HUD label (the M2 UI font is a subset: run Tools/Fonts/subset_fonts.py after changing these).</summary>
        public static string DisplayName(WeaponKind kind) => kind switch
        {
            WeaponKind.Shotgun => "ショットガン",
            WeaponKind.Rocket => "ロケット",
            WeaponKind.Laser => "レーザー",
            WeaponKind.Hanabi => "花火砲",
            _ => "マシンガン",
        };
    }
}
