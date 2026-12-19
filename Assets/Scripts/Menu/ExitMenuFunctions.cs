using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

public static class ExitMenuFunctions
{
    //This display the exit menu
    public static void DisplayExitMenu(bool isDisplaying)
    {
        ExitMenu existing = GameObject.FindAnyObjectByType<ExitMenu>(FindObjectsInactive.Include);
        GameObject exitMenu = existing != null ? existing.gameObject : null;

        bool videoIsPlaying = OGVideoPlayerFunctions.VideoIsPlaying();

        if (videoIsPlaying == false)
        {
            if (isDisplaying == true)
            {

                if (exitMenu == null)
                {
                    GameObject exitMenuPrefab = Resources.Load(OGGetAddress.menus + "ExitMenu") as GameObject;
                    exitMenu = GameObject.Instantiate(exitMenuPrefab);
                    exitMenu.name = "ExitMenu";
                }

                if (exitMenu != null)
                {
                    if (exitMenu.activeSelf == false)
                        exitMenu.SetActive(true);

                    MissionFunctions.PauseGame(false);

                    //This selects the button for when players are using the controller
                    Button firstButton = exitMenu.GetComponentInChildren<Button>();
                    if (firstButton != null)
                        firstButton.Select();
                }
            }
            else
            {
                if (exitMenu != null)
                {
                    exitMenu.SetActive(false);
                }

                MissionFunctions.ResumeGame();
            }
        }
    }

    // Removes active and inactive exit menus (old mission/session leftovers).
    public static void DestroyAllExitMenus()
    {
        ExitMenu[] menus = GameObject.FindObjectsByType<ExitMenu>(
            FindObjectsInactive.Include, FindObjectsSortMode.None);

        foreach (ExitMenu menu in menus)
        {
            if (menu != null)
                GameObject.Destroy(menu.gameObject);
        }
    }
}
