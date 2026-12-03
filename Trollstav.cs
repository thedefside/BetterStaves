using System;
using System.Collections;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace BetterStaves;

internal static class TrollstavChanges
{
    private const string HealthKey = "BetterStaves_TrollMaxHealth";

    [ThreadStatic]
    private static List<Character>? _spawning;

    internal static bool IsTrollSpawn(SpawnAbility ability) =>
        ability.gameObject.name == "staff_redtroll_spawn(Clone)" &&
        ability.m_spawnPrefab != null &&
        ability.m_spawnPrefab.Length == 1 &&
        ability.m_spawnPrefab[0] != null &&
        ability.m_spawnPrefab[0].name == "Troll_Summoned";

    internal static IEnumerator TrackSpawn(SpawnAbility ability, IEnumerator original, Player caster, int quality)
    {
        bool waited = false;
        try
        {
            while (true)
            {
                if (waited && SpawnSystem.GetNrOfInstances(ability.m_spawnPrefab[0], ability.transform.position, 0f) >= 1)
                {
                    caster.Message(MessageHud.MessageType.Center, ability.m_maxSummonReached);
                    UnityEngine.Object.Destroy(ability.gameObject);
                    yield break;
                }
                var spawned = new List<Character>();
                List<Character>? previous = _spawning;
                bool moved;
                try
                {
                    _spawning = spawned;
                    moved = original.MoveNext();
                }
                finally
                {
                    _spawning = previous;
                }

                foreach (Character troll in spawned)
                    InitializeTroll(troll, caster, quality);
                if (!moved)
                    yield break;
                waited = true;
                yield return original.Current;
            }
        }
        finally
        {
            (original as IDisposable)?.Dispose();
        }
    }

    internal static void RecordSpawn(Character character)
    {
        if (_spawning != null && character.gameObject.name == "Troll_Summoned(Clone)")
            _spawning.Add(character);
    }

    private static void InitializeTroll(Character troll, Player caster, int quality)
    {
        ZNetView view = troll.GetComponent<ZNetView>();
        if (view == null || !view.IsValid() || !view.IsOwner())
        {
            BetterStavesPlugin.Log.LogError("Cannot initialize Trollstav summon: its network view is not owned or valid.");
            return;
        }

        float maxHealth = 600f * quality;
        ZDO zdo = view.GetZDO();
        zdo.Set(HealthKey, maxHealth);
        troll.SetMaxHealth(maxHealth);
        troll.SetHealth(maxHealth);
        caster.RaiseSkill(Skills.SkillType.BloodMagic, 1.5f);
    }

    internal static bool RestoreMaxHealth(Character character)
    {
        ZNetView view = character.GetComponent<ZNetView>();
        if (view == null || !view.IsValid() || !view.IsOwner())
            return false;
        float health = view.GetZDO().GetFloat(HealthKey, 0f);
        if (health <= 0f)
            return false;
        character.SetMaxHealth(health);
        return true;
    }

}

[HarmonyPatch(typeof(SpawnAbility), nameof(SpawnAbility.Setup))]
internal static class TrollstavSetupPatch
{
    private static void Prefix(SpawnAbility __instance, Character owner, ItemDrop.ItemData item)
    {
        if (!BetterStavesPlugin.Trollstav.Value || !TrollstavChanges.IsTrollSpawn(__instance) ||
            owner is not Player || item?.m_dropPrefab == null || item.m_dropPrefab.name != "StaffRedTroll")
            return;
        __instance.m_maxSpawned = 1;
    }
}

[HarmonyPatch(typeof(SpawnAbility), "Spawn")]
internal static class TrollstavSpawnPatch
{
    private static void Postfix(SpawnAbility __instance, ref IEnumerator __result,
        Character ___m_owner, ItemDrop.ItemData ___m_weapon)
    {
        if (!BetterStavesPlugin.Trollstav.Value || !TrollstavChanges.IsTrollSpawn(__instance) ||
            ___m_owner is not Player caster || ___m_weapon?.m_dropPrefab == null ||
            ___m_weapon.m_dropPrefab.name != "StaffRedTroll")
            return;
        __result = TrollstavChanges.TrackSpawn(__instance, __result, caster, ___m_weapon.m_quality);
    }
}

[HarmonyPatch(typeof(Character), "Awake")]
internal static class TrollstavCharacterAwakePatch
{
    private static void Postfix(Character __instance) => TrollstavChanges.RecordSpawn(__instance);
}

[HarmonyPatch(typeof(Character), "SetupMaxHealth")]
internal static class TrollstavHealthPatch
{
    private static bool Prefix(Character __instance) => !TrollstavChanges.RestoreMaxHealth(__instance);
}

