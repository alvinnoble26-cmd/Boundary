using System.Collections.Generic;
using UnityEngine;

public class AbilityRegistry : MonoBehaviour
{
    private Dictionary<AbilityId, IAbility> map = new Dictionary<AbilityId, IAbility>();

    private void Awake()
    {
        map.Clear();

        var abilities = GetComponents<IAbility>();
        foreach (var ability in abilities)
            Register(ability);
#if (UNITY_EDITOR || DEVELOPMENT_BUILD || BOUNDARY_ALIEN_METROPOLIS) && !BOUNDARY_LEGACY_STADIUM && !BOUNDARY_LEGACY_METROPOLIS
        if (ColiseumMap.Selected)
            foreach (var entry in ColiseumCosmicAbility.Tactical)
                if (entry.Id == AbilityId.Echo || ColiseumCosmicAbility.IsField(entry.Id)) Register(entry);
#endif
    }

    public static string DisplayName(AbilityId id)
    {
#if (UNITY_EDITOR || DEVELOPMENT_BUILD || BOUNDARY_ALIEN_METROPOLIS) && !BOUNDARY_LEGACY_STADIUM && !BOUNDARY_LEGACY_METROPOLIS
        if (ColiseumMap.Selected)
            foreach (var entry in ColiseumCosmicAbility.Tactical)
                if (entry.Id == id) return entry.Name;
#endif
        return id.ToString();
    }

    public bool TryGet(AbilityId id, out IAbility ability)
    {
        return map.TryGetValue(id, out ability);
    }

    public void Register(IAbility ability)
    {
        if (ability != null && (ability.Id == AbilityId.Slide || LoadoutManager.IsAbilityEnabled(ability.Id)))
            map[ability.Id] = ability;
    }
}
