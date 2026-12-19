using UnityEngine;

// M01 - RPG bootstrap. Creates the persistent RPG singletons once per run
// and wires event subscriptions + save hooks. Idempotent: safe to call from
// tests, menu flow and the runtime initializer alike.
public static class RPGBootstrap
{
    private static bool initialized = false;

    // BeforeSceneLoad (not After): also fires when entering play mode with
    // the scene already open (fast enter-playmode), so the profile always
    // exists even before the first scene load. Idempotent either way.
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    public static void EnsureAll()
    {
        if (initialized)
            return;

        initialized = true;
        PlayerProfile.Ensure();
        FootVitals.Ensure();
        FootStatusHUD.Ensure();
        FootEnemyDirector.Ensure();
        PlanetNpcDirector.Ensure();
        RPGAutosave.Ensure();
        RPGSaveManager.InstallHooks();
        VerticalSliceSession.Ensure();
        VerticalSliceFunctions.InstallHooks();
        Progression.SubscribeEvents();
        RPGNewGame.SubscribeEvents();
    }
}
