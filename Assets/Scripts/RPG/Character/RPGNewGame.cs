using System;
using UnityEngine;

// M02 - New-game assembly. Listens for "new_game_started" (emitted by
// GalaxyModeFunctions.StartGalaxyMode, never by ContinueGalaxyMode) and
// builds a fresh profile: identity from the character screen, attributes
// from the species/profession catalogs, starting kit, and a small standing
// grant for the selected faction (data now, effects in M06).
public static class RPGNewGame
{
    // M02 decision: selected faction starts slightly friendly.
    public const int StartingFactionStanding = 5;

    private static bool subscribed = false;

    public static void SubscribeEvents()
    {
        if (subscribed)
            return;

        subscribed = true;
        RPGEventBus.Subscribe("new_game_started", OnNewGame);
    }

    private static void OnNewGame(string detail)
    {
        try
        {
            PlayerProfile.Ensure();
            PlayerProfile profile = PlayerProfile.Instance;
            if (profile == null)
                return;

            PlayerProfileFunctions.ResetNew(profile);
            CharacterCatalogFunctions.ApplyStartingAttributes(profile, profile.speciesId, profile.professionId);
            CharacterCatalogFunctions.ApplyStartingKit(profile, profile.professionId);

            if (string.IsNullOrEmpty(profile.factionId) == false)
                ReputationFunctions.AddStanding(profile, profile.factionId, StartingFactionStanding);

            RPGEventBus.Emit("profile_loaded", profile.characterName ?? "");

            try
            {
                HudFunctions.AddToMissionLog("Nueva partida: " + profile.characterName
                    + " (" + profile.speciesId + " / " + profile.professionId + ").");
            }
            catch (Exception) { }
        }
        catch (Exception e)
        {
            Debug.LogWarning("[RPG] New game setup failed: " + e.Message);
        }
    }
}
