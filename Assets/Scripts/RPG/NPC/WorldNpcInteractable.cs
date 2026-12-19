using UnityEngine;
using UnityEngine.InputSystem;

// H1/M04 - World NPC interaction. The character prefab carries this
// component disabled-by-default (Awake hides it while def is null); the
// PlanetNpcDirector binds an NpcType row after instancing. On foot, standing
// in range shows a HUD prompt and Y opens the role screen.
public class WorldNpcInteractable : MonoBehaviour
{
    public NpcType def;

    private bool configured;
    private bool promptShown;

    public bool IsConfigured { get { return configured && def != null; } }

    public void Configure(NpcType npcDef)
    {
        def = npcDef;
        configured = npcDef != null;
        promptShown = false;
        enabled = configured;
    }

    private void Awake()
    {
        // Player prefabs share these character assets: stay inert unless the
        // spawner explicitly configures this instance as an NPC.
        if (configured == false || def == null)
            enabled = false;
    }

    private void Update()
    {
        if (configured == false || def == null)
            return;

        if (GalaxyModeScreen.IsWorldOverlayOpen)
            return;

        if (Time.timeScale == 0f)
            return;

        if (GalaxyPlanetEntry.IsOnPlanet == false
            || GalaxyPlanetEntry.IsTransitioning
            || GalaxyMapController.IsMapOpen
            || GalaxyMapController.IsTraveling)
        {
            promptShown = false;
            return;
        }

        GroundCharacterController walker = GroundCharacterController.Instance;
        if (walker == null || walker.IsActive == false || walker.CharacterObject == null)
        {
            promptShown = false;
            return;
        }

        bool driving = false;
        try
        {
            if (walker.CharacterAnimator != null)
                driving = walker.CharacterAnimator.GetBool("Driving");
        }
        catch (System.Exception) { driving = false; }

        if (driving)
        {
            promptShown = false;
            return;
        }

        Vector3 delta = walker.CharacterObject.transform.position - transform.position;
        delta.y = 0f;
        float range = Mathf.Max(1f, def.interactionRange);

        if (delta.sqrMagnitude > range * range)
        {
            promptShown = false;
            return;
        }

        if (promptShown == false)
        {
            promptShown = true;
            ShowPrompt();
        }

        if (WasInteractPressed())
        {
            promptShown = false;
            OpenRoleScreen();
        }
    }

    private static bool WasInteractPressed()
    {
        Keyboard keyboard = Keyboard.current;
        if (keyboard != null && keyboard.yKey.wasPressedThisFrame)
            return true;

        Gamepad gamepad = Gamepad.current;
        if (gamepad != null && gamepad.dpad.up.wasPressedThisFrame)
            return true;

        return false;
    }

    private void ShowPrompt()
    {
        bool missionGiver = string.Equals(def.role, "mission_giver",
            System.StringComparison.OrdinalIgnoreCase);
        string action = missionGiver ? "hablar de la escolta" : "comerciar";

        try { HudFunctions.AddToMissionLog("[" + def.displayName + "] Pulsa Y para " + action + "."); }
        catch (System.Exception) { }

        try
        {
            HudFunctions.DisplayHint("Y — " + def.displayName + " ("
                + (missionGiver ? "Misión" : "Comercio") + ")");
        }
        catch (System.Exception) { }
    }

    private void OpenRoleScreen()
    {
        if (string.Equals(def.role, "mission_giver", System.StringComparison.OrdinalIgnoreCase))
            VerticalSliceScreen.OpenMissionGiver(def);
        else
            VerticalSliceScreen.OpenMerchant(def);
    }
}
