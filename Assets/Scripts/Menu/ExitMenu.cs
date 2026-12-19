using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class ExitMenu : MonoBehaviour
{
    public void ReturnToGame()
    {
        ExitMenuFunctions.DisplayExitMenu(false);
    }

    public void ExitGame()
    {
        // Escape -> return to main menu must persist the current situation
        // (space / planet ship / on-foot position and context).
        GalaxySaveManager.SaveCurrentGalaxyMode();

        AudioFunctions.UnmuteSelectedAudio("voicevolume");
        AudioFunctions.UnmuteSelectedAudio("externalvolume");
        AudioFunctions.UnmuteSelectedAudio("enginevolume");
        AudioFunctions.UnmuteSelectedAudio("explosionsvolume");
        AudioFunctions.UnmuteSelectedAudio("cockpitvolume");

        MissionFunctions.UnloadMission();
    }
}
