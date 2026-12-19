    public enum AbilityId
    {
        Teleport,
        // Retained for serialized and network compatibility; disabled by LoadoutManager.
        Slide,
        Dash,
        BlackThrow,
        AttractThrow,
        RepelThrow,
        Grapple = 6,
        Hollow = 7,
        Void = 8,
        Bullseye = 9,
        Charge = 10,
        Slice = 11,
        // Small temporary platform with two independently-cooling charges.
        Base = 12,
        // Permanent animated back tentacles with a three-strike activation cycle.
        // Appended to preserve existing IDs; older clients cannot equip Spider.
        Spider = 13,
        // Retired playtest IDs. Keep their serialized values reserved in every build.
        [System.Obsolete("Reserved playtest ability ID.")] Sever = 14,
        [System.Obsolete("Reserved playtest ability ID.")] Wheel = 15,
        [System.Obsolete("Reserved playtest ability ID.")] MeteorDrop = 16,
#if (UNITY_EDITOR || DEVELOPMENT_BUILD || BOUNDARY_ALIEN_METROPOLIS) && !BOUNDARY_LEGACY_STADIUM && !BOUNDARY_LEGACY_METROPOLIS
        // Retired Coliseum loadout values remain reserved.
        Pulsar = 17,
        DarkMatter = 18,
        LensingDome = 19,
        Magnetar = 20,
        HorizonLine = 21,
        AccretionJet = 22,
        WhiteDwarf = 23,
        Echo = 24,
#endif
        // Repulse,
        // Attract,
        // BlackHoleProjectile,
    }
