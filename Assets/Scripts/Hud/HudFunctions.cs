using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

public static class HudFunctions
{
    private static readonly Color CrosshairLockedColor = new Color(1f, 0.18f, 0.12f, 1f);
    private static readonly Color AutoaimLabelColor = new Color(0.35f, 0.85f, 1f, 1f);

    #region hud start and unload functions

    //This creates the hud
    public static void CreateHud()
    {
        GameObject hudPrefab = Resources.Load(OGGetAddress.hud + "Hud") as GameObject;
        GameObject hudGO = GameObject.Instantiate(hudPrefab);

        hudGO.name = "Hud";
        Hud hudScript = hudGO.AddComponent<Hud>();

        LoadRadarCamera();
    }

    //This finds the main ship reference
    public static void FindMainShip(Hud hud)
    {
        if (hud.scene == null)
        {
            hud.scene = SceneFunctions.GetScene();
        }

        if (hud.scene != null)
        {
            if (hud.scene.mainShip != null)
            {
                hud.mainShip = hud.scene.mainShip.GetComponent<Ship>();
            }
        }
    }

    //This calls the unloading function before unloading the hud object itself
    public static void UnloadHud()
    {
        Hud hud = GetHud();

        UnloadRadarCamera();

        if (hud != null)
        {
            GameObject.Destroy(hud.gameObject);
        }
    }

    //This unloads the radar camera
    public static void UnloadRadarCamera()
    {
        GameObject radarCamera = GameObject.Find("Radar Camera");

        if (radarCamera != null)
        {
            GameObject.Destroy(radarCamera);
        }
    }

    #endregion

    #region hud main functions

    //This adds information to the ship log
    public static void AddToMissionLog(string message)
    {
        Text missionLog = FindText("MissionLog");

        if (missionLog != null)
        {
            missionLog.text = message.ToUpper();
        }
    }

    //This adds information to the ship log
    public static void AddToMessageLog(string message)
    {
        Text missionLog = FindText("MessageLog");

        missionLog.text = "<< " + message + " >>";
    }

    //This displays a hint on the screen
    public static void DisplayHint(string hintText)
    {
        Text text = FindText("HintText");

        text.text = hintText;

        CanvasGroup hintCanvas = FindCanvasGroup("Hint");

        Task a = new Task(FadeInAndOutCanvasGroup(hintCanvas, 5));
    }

    //This displays a hint on the screen
    public static void DisplayChoice(string choiceUp, string choiceDown, string choiceRight, string choiceLeft, float displayTime)
    {
        Text text = FindText("HintText");

        text.text = "UP" + choiceUp + "\n" + "DOWN" + choiceDown + "\n" + "RIGHT" + choiceRight + "\n" + "LEFT" + choiceLeft;

        CanvasGroup hintCanvas = FindCanvasGroup("Hint");

        Task a = new Task(FadeInAndOutCanvasGroup(hintCanvas, displayTime));
    }

    //This displays ship info on the hud
    public static void DisplayShipInfo(Hud hud)
    {
        if (hud == null || hud.mainShip == null || hud.mainShip.flightControlSystem_Small == null)
        {
            return;
        }

        Text shipInfoText = FindText("ShipInfo");
        Ship mainShip = hud.mainShip;

        if (mainShip != null)
        {
            if (mainShip.flightControlSystem_Small.shipRigidbody != null)
            {
                int speedValue = (int)(mainShip.flightControlSystem_Small.shipRigidbody.linearVelocity.magnitude * 3.6f);
                int throttleValue = mainShip.speedRating > 0f
                    ? (int)((mainShip.flightControlSystem_Small.thrustSpeed / mainShip.speedRating) * 100)
                    : 0;

                string speed = Mathf.Clamp(speedValue, 0, 999).ToString("000");
                string throttle = Mathf.Clamp(throttleValue, 0, 999).ToString("000") + "%";

                // The current HUD uses one text box per info button instead of a single
                // multiline ShipInfo text box, so update both representations.
                Text speedText = FindTextUnderParent(hud, "InfoButton_Speed");
                Text throttleText = FindTextUnderParent(hud, "InfoButton_Throttle");
                Text throttlePercentValue = FindTextByNameUnderParent(hud, "ThrottleStatusRow", "PercentValue");
                Text weaponText = FindTextUnderParent(hud, "InfoButton_Weapon");
                Text modeText = FindTextUnderParent(hud, "InfoButton_Mode");
                Text numberText = FindTextUnderParent(hud, "InfoButton_Number");
                Text matchSpeedText = FindTextUnderParent(hud, "InfoButton_MatchSpeed");
                Text wepText = FindTextUnderParent(hud, "InfoButton_WEP");

                if (speedText != null)
                {
                    speedText.text = speed;
                }

                if (throttleText != null)
                {
                    throttleText.text = throttle;
                }

                if (throttlePercentValue != null)
                {
                    throttlePercentValue.text = throttle;
                }

                CacheSystemPowerBars(hud);
                if (hud.throttleStatusBar != null)
                {
                    hud.throttleStatusBar.fillAmount = Mathf.Clamp01(throttleValue / 100f);
                }

                string weapponType = "LSR";
                string weaponMode = "SNG";
                string weaponNum = "INF";

                if (mainShip.weaponManagement != null)
                {
                    weapponType = mainShip.weaponManagement.weaponType.ToString();

                    if (weapponType == "lasers")
                    {
                        weapponType = "LSR";
                    }
                    else if (weapponType == "ion")
                    {
                        weapponType = "ION";
                    }
                    else if (weapponType == "torpedos" || weapponType == "torpedoes")
                    {
                        weapponType = "TRP";
                    }
                    else if (weapponType == "plasma")
                    {
                        weapponType = "PLS";
                    }

                    weaponMode = mainShip.weaponManagement.weaponMode.ToString();

                    if (weaponMode == "single")
                    {
                        weaponMode = "SNG";
                    }
                    else if (weaponMode == "dual")
                    {
                        weaponMode = "DL";
                    }
                    else if (weaponMode == "all")
                    {
                        weaponMode = "ALL";
                    }

                    if (mainShip.weaponManagement.weaponType == "torpedos" || mainShip.weaponManagement.weaponType == "torpedoes")
                    {
                        weaponNum = mainShip.weaponManagement.torpedoTubes != null
                            ? mainShip.weaponManagement.torpedoTubes.torpedoNumber.ToString()
                            : "0";
                    }
                }

                string matchSpeed = "OFF";

                if (mainShip.flightControlSystem_Small.matchSpeed == true)
                {
                    matchSpeed = "ON";
                }

                string wep = "OFF";

                if (mainShip.flightControlSystem_Small.wep == true)
                {
                    wep = "ON";
                }

                if (weaponText != null)
                {
                    weaponText.text = weapponType;
                }

                if (modeText != null)
                {
                    modeText.text = weaponMode;
                }

                if (numberText != null)
                {
                    numberText.text = weaponNum;
                }

                if (matchSpeedText != null)
                {
                    matchSpeedText.text = matchSpeed;
                }

                if (wepText != null)
                {
                    wepText.text = wep;
                }

                if (shipInfoText == null)
                {
                    return;
                }

                shipInfoText.text =
                    "SPD:" + speed +
                    "\nTHR:" + throttle +
                    "\nMSP:" + matchSpeed +
                    "\nWEP:" + wep +
                    "\nWPN:" + weapponType +
                    "\nMDE:" + weaponMode +
                    "\nNUM:" + weaponNum +
                    "\nHULL:" + ((int)mainShip.energyManagementSystem.hullLevel).ToString().ToUpper() +
                    "\nSHD:" + ((int)mainShip.energyManagementSystem.shieldLevel).ToString().ToUpper();
            }
        }
    }

    //This updates the top-right shield gauge: the ship silhouette in the
    //centre is tinted by hull state, and each shield arc (front pair / rear
    //pair) is tinted green->yellow->red by its own level and disappears at 0.
    //The silhouette sprite follows the current ship type (hexagon fallback).
    public static void DisplayShieldStatus(Hud hud)
    {
        if (hud == null || hud.mainShip == null || hud.mainShip.energyManagementSystem == null || Time.timeScale == 0)
        {
            return;
        }

        if (hud.shieldFrontOutside == null)
        {
            hud.shieldFrontOutside = FindShieldArc(hud, "ShieldFrontOutside");
        }

        if (hud.shieldInsideFront == null)
        {
            hud.shieldInsideFront = FindShieldArc(hud, "ShieldInsideFront");
        }

        if (hud.shieldRearOutside == null)
        {
            hud.shieldRearOutside = FindShieldArc(hud, "ShieldRearOutside");
        }

        if (hud.shieldInsideRear == null)
        {
            hud.shieldInsideRear = FindShieldArc(hud, "ShieldInsideRear");
        }

        if (hud.shieldFrontPercentText == null)
        {
            hud.shieldFrontPercentText = FindTextByNameUnderParent(hud, "Shield", "ShieldFrontPercent");
        }

        if (hud.shieldRearPercentText == null)
        {
            hud.shieldRearPercentText = FindTextByNameUnderParent(hud, "Shield", "ShieldRearPercent");
        }

        if (hud.shipStatusIcon == null)
        {
            Transform icon = hud.transform.Find("Hud/Shield/ShipIcon");

            if (icon != null)
            {
                hud.shipStatusIcon = icon.GetComponent<Image>();
            }
        }

        if (hud.shieldFrontOutside == null || hud.shieldInsideFront == null || hud.shieldRearOutside == null || hud.shieldInsideRear == null)
        {
            return;
        }

        UpdateShipStatusIcon(hud);

        float shieldRating = hud.mainShip.shieldRating;
        float frontLevel = hud.mainShip.energyManagementSystem.frontShieldLevel;
        float rearLevel = hud.mainShip.energyManagementSystem.rearShieldLevel;
        float hullLevel = hud.mainShip.energyManagementSystem.hullLevel;
        float hullRating = hud.mainShip.hullRating;
        bool shieldCritical = false;

        if (shieldRating > 0f)
        {
            float halfRating = Mathf.Max(shieldRating / 2f, 1f);
            float frontFraction = Mathf.Clamp01(frontLevel / halfRating);
            float rearFraction = Mathf.Clamp01(rearLevel / halfRating);

            TintShieldArc(hud.shieldFrontOutside, frontFraction);
            TintShieldArc(hud.shieldInsideFront, frontFraction);
            TintShieldArc(hud.shieldRearOutside, rearFraction);
            TintShieldArc(hud.shieldInsideRear, rearFraction);

            if (hud.shieldFrontPercentText != null)
            {
                hud.shieldFrontPercentText.text = Mathf.RoundToInt(frontFraction * 100f) + "%";
                hud.shieldFrontPercentText.color = StatusColor(frontFraction);
            }

            if (hud.shieldRearPercentText != null)
            {
                hud.shieldRearPercentText.text = Mathf.RoundToInt(rearFraction * 100f) + "%";
                hud.shieldRearPercentText.color = StatusColor(rearFraction);
            }

            shieldCritical = frontFraction < 0.25f || rearFraction < 0.25f;
        }
        else
        {
            TintShieldArc(hud.shieldFrontOutside, 0f);
            TintShieldArc(hud.shieldInsideFront, 0f);
            TintShieldArc(hud.shieldRearOutside, 0f);
            TintShieldArc(hud.shieldInsideRear, 0f);

            if (hud.shieldFrontPercentText != null)
            {
                hud.shieldFrontPercentText.text = "0%";
                hud.shieldFrontPercentText.color = StatusColor(0f);
            }

            if (hud.shieldRearPercentText != null)
            {
                hud.shieldRearPercentText.text = "0%";
                hud.shieldRearPercentText.color = StatusColor(0f);
            }
        }

        if (hud.shipStatusIcon != null)
        {
            if (hullRating > 0f)
            {
                hud.shipStatusIcon.color = StatusColor(Mathf.Clamp01(hullLevel / hullRating));
            }
            else
            {
                hud.shipStatusIcon.color = StatusColor(1f);
            }
        }

        //Red edge alert while any arc or the hull is critical (<25%).
        bool hullCritical = hullRating > 0f && hullLevel < hullRating * 0.25f;

        DisplayCriticalAlert(hud, shieldCritical || hullCritical);
    }

    private static Image FindShieldArc(Hud hud, string arcName)
    {
        Transform arc = hud.transform.Find("Hud/Shield/" + arcName);

        if (arc != null)
        {
            return arc.GetComponent<Image>();
        }

        return null;
    }

    //Loads the silhouette for the current ship type (cached; hexagon fallback).
    private static void UpdateShipStatusIcon(Hud hud)
    {
        if (hud.shipStatusIcon == null || hud.mainShip == null)
        {
            return;
        }

        string shipType = hud.mainShip.type;

        if (shipType == hud.shipStatusIconType)
        {
            return;
        }

        hud.shipStatusIconType = shipType;

        Sprite icon = Resources.Load<Sprite>("Hud/shield/" + ShieldIconName(shipType));

        if (icon == null)
        {
            Debug.LogWarning("[Hud] Shield icon not found for ship type '" + shipType + "' (tried 'Hud/shield/" + ShieldIconName(shipType) + "'), keeping fallback.");
            icon = Resources.Load<Sprite>("Hud/shield/ShieldBase");
        }

        if (icon != null)
        {
            hud.shipStatusIcon.sprite = icon;
        }
    }

    //Maps ship type names to the _Shield-* icon basenames (exact case).
    //Unmapped ships fall back to the hexagon in UpdateShipStatusIcon.
    private static string ShieldIconName(string shipType)
    {
        switch (shipType)
        {
            case "xwing": return "_Shield-XWing";
            case "ywing":
            case "btl-b_ywing": return "_Shield-YWing";
            case "bwing": return "_Shield-BWing";
            case "ewing": return "_Shield-EWing";
            case "awing": return "_Shield-AWing";
            case "arc170": return "_Shield-ARC170";
            case "z95_headhunter": return "_Shield-Z95";
            case "yt1300": return "_Shield-YT1300";
            case "n1_starfighter": return "_Shield-N1";
            case "firespray": return "_Shield-Firespray";
            case "lambdaclassshuttle": return "_Shield-Lambda";
            case "skipray_blastboat": return "_Shield-Skipray";
            case "cloakshape": return "_Shield-Cloakshape";
            case "v38": return "_Shield-V38";
            case "vwing": return "_Shield-Vwing";
            case "tie_fighter": return "_Shield-TIEF";
            case "tie_interceptor":
            case "tie_interceptor_181":
            case "tie_interceptor_royal": return "_Shield-TIEInt";
            case "tie_bomber":
            case "tie_heavy_bomber":
            case "tie_advanced_bomber": return "_Shield-TIEB";
            case "tie_advanced": return "_Shield-TIEAdv";
            case "corellian_corvette": return "_Shield-Corvette";
            case "carrack_cruiser": return "_Shield-Carrack";
            case "arquitens_light_cruiser_mark1":
            case "arquitens_light_cruiser_mark2": return "_Shield-Arquitens";
            default: return "_Shield-" + shipType;
        }
    }

    //Green -> yellow -> red by fraction; fully depleted arcs disappear.
    private static void TintShieldArc(Image arc, float fraction)
    {
        if (arc == null)
        {
            return;
        }

        if (fraction <= 0f)
        {
            Color hidden = arc.color;
            hidden.a = 0f;
            arc.color = hidden;
            return;
        }

        Color tinted = StatusColor(fraction);
        tinted.a = 1f;
        arc.color = tinted;
    }

    private static Color StatusColor(float fraction)
    {
        Color full = new Color(0.2f, 1f, 0.35f, 1f);
        Color half = new Color(1f, 0.85f, 0.2f, 1f);
        Color empty = new Color(1f, 0.15f, 0.1f, 1f);

        if (fraction > 0.5f)
        {
            return Color.Lerp(half, full, (fraction - 0.5f) * 2f);
        }

        return Color.Lerp(empty, half, fraction * 2f);
    }

    //Pulses the red CriticalAlert vignette (screen edges only). Uses its own
    //CanvasGroup so it never fights the white damage ScreenFlash.
    public static void DisplayCriticalAlert(Hud hud, bool critical)
    {
        if (hud.criticalAlert == null)
        {
            Transform alert = hud.transform.Find("CriticalAlert");

            if (alert != null)
            {
                hud.criticalAlert = alert.GetComponent<CanvasGroup>();
            }
        }

        if (hud.criticalAlert == null)
        {
            return;
        }

        if (critical == true)
        {
            float blink = Mathf.PingPong(Time.unscaledTime * 1.5f, 1f);
            hud.criticalAlert.alpha = 0.2f + 0.45f * blink;
        }
        else
        {
            hud.criticalAlert.alpha = 0f;
        }
    }

    private static string TargetRelation(Hud hud, string targetAllegiance)
    {
        if (string.IsNullOrEmpty(targetAllegiance) == false
            && hud.mainShip != null
            && targetAllegiance == hud.mainShip.allegiance)
        {
            return "friend";
        }

        if (hud.mainShip != null
            && TargetingSystemFunctions.GetHostility(hud.mainShip, targetAllegiance) == true)
        {
            return "enemy";
        }

        return "neutral";
    }

    private static string lastBraceLog = "";
    private static string lastArrowLog = "";
    private static string lastDotLog = "";

    private static void LogTintChange(ref string last, string site, string relation, Color color)
    {
        // Console logging removed (spammed every relation change); the tint is
        // still applied, only the Debug.Log line is gone.
        last = "[Hud] " + site + " relation=" + relation + " color=" + color.ToString();
    }
    //Relation colour shared by target braces, edge arrow and radar dots:
    //green friend, red enemy, untouched white neutral.
    private static Color RelationTintColor(string relation)
    {
        if (relation == "friend")
        {
            return new Color(0.2f, 1f, 0.35f, 1f);
        }

        if (relation == "enemy")
        {
            return new Color(1f, 0.15f, 0.1f, 1f);
        }

        return Color.white;
    }

    //Allegiance of any targetable object (ships, large ships; props are neutral).
    private static string TargetObjectAllegiance(GameObject target)
    {
        if (target == null)
        {
            return null;
        }

        Ship ship = target.GetComponent<Ship>();

        if (ship == null)
        {
            ship = target.GetComponentInChildren<Ship>();
        }

        if (ship != null)
        {
            return ship.allegiance;
        }

        FlightControlSystem_Large largeShip = target.GetComponent<FlightControlSystem_Large>();

        if (largeShip == null)
        {
            largeShip = target.GetComponentInChildren<FlightControlSystem_Large>();
        }

        if (largeShip != null && largeShip.ship != null)
        {
            return largeShip.ship.allegiance;
        }

        return null;
    }

    //Swaps the TargetDisplay frame sprite (neutral/friend/enemy). Cached so
    //the Resources load only happens when the relation actually changes.
    private static void SetTargetFrame(Hud hud, string relation)
    {
        if (hud.targetFrame == null)
        {
            return;
        }

        if (relation == hud.targetFrameRelation)
        {
            return;
        }

        hud.targetFrameRelation = relation;

        Sprite frame = Resources.Load<Sprite>("Hud/Target_frame_" + relation);

        if (frame == null)
        {
            Debug.LogWarning("[Hud] Target frame sprite missing: 'Hud/Target_frame_" + relation + "', keeping neutral.");
            frame = Resources.Load<Sprite>("Hud/Target_frame_neutral");
        }

        if (frame != null)
        {
            hud.targetFrame.sprite = frame;
        }
    }

    //This displays the front radar
    public static void DisplayFrontRadar(Hud hud)
    {
        // On foot the compass replaces the radar: skip the dot work and let
        // GroundCompass keep the Radar group hidden.
        if (GroundCharacterController.Instance != null && GroundCharacterController.Instance.IsActive)
        {
            return;
        }

        CanvasGroup radar = FindCanvasGroup("Radar");

        if (hud.scene == null)
        {
            hud.scene = SceneFunctions.GetScene();
        }
        
        if (radar != null)
        {
            if (Time.timeScale != 0)
            {
                GameObject playerTarget = null;

                if (hud.mainShip != null)
                {
                    playerTarget = hud.mainShip.targetingSystem.target;
                }
                
                Vector2 radarPosition = new Vector2();
                Vector2 radarDirection = new Vector2();
                float yPositionRadar;
                float xPositionRadar;
                float forwardRadar;
                int radarNumber = 0;

                float radarRadius = ((radar.GetComponent<RectTransform>().rect.width / 2f) / 100f) * 90f;

                if (hud.radarTarget == null)
                {
                    hud.radarTarget = GameObject.Find("RadarTarget");
                    hud.radarTarget.SetActive(false);
                }

                if (hud.radarTargets == null)
                {
                    hud.radarTargets = new List<GameObject>();
                }

                if (hud.radarTargetSelected == null)
                {
                    hud.radarTargetSelected = GameObject.Find("RadarTargetSelected");
                }

                if (hud.scene != null)
                {
                    if (hud.radarTargetSelected != null & hud.scene.objectPool != null & hud.radarTargets != null)
                    {
                        //This generates the radar icons
                        if (hud.radarTargets.Count < hud.scene.objectPool.Count)
                        {
                            var clone = GameObject.Instantiate(hud.radarTarget) as GameObject;
                            clone.transform.SetParent(radar.transform);
                            clone.transform.localScale = Vector3.one;
                            hud.radarTargets.Add(clone);
                        }
                        else if (hud.radarTargets.Count > hud.scene.objectPool.Count)
                        {
                            //This clears the radar dots when there are too many
                            foreach (GameObject radarDotTemp in hud.radarTargets)
                            {
                                GameObject.Destroy(radarDotTemp);
                            }

                            hud.radarTargets.Clear();
                        }

                        //This cycles through all the ships in the list
                        foreach (GameObject ship in hud.scene.objectPool)
                        {
                            if (ship != null)
                            {
                                GameObject mainShip = hud.scene.mainShip;

                                if (mainShip != null)
                                {
                                    //This gets the vector3 of the target
                                    Vector3 targetPositionRadar = ship.transform.position - mainShip.transform.position;

                                    //This determines the objects relative position and size
                                    yPositionRadar = Vector3.Dot(mainShip.transform.up, targetPositionRadar.normalized);
                                    xPositionRadar = Vector3.Dot(mainShip.transform.right, targetPositionRadar.normalized);
                                    forwardRadar = Vector3.Dot(mainShip.transform.forward, targetPositionRadar.normalized);

                                    if (forwardRadar > 0)
                                    {
                                        radarPosition = new Vector2(xPositionRadar * radarRadius, yPositionRadar * radarRadius);
                                    }
                                    else
                                    {
                                        radarDirection = new Vector2(xPositionRadar, yPositionRadar) - new Vector2(0, 0);
                                        radarDirection = radarDirection.normalized * radarRadius;
                                        radarPosition = new Vector2(0, 0) + radarDirection;
                                    }

                                    //Activates the dots
                                    if (radarNumber <= hud.radarTargets.Count - 1)
                                    {
                                        if (ship.activeSelf == false)
                                        {
                                            hud.radarTargets[radarNumber].SetActive(false);
                                        }
                                        else
                                        {
                                            hud.radarTargets[radarNumber].SetActive(true);
                                        }

                                        hud.radarTargets[radarNumber].transform.localPosition = radarPosition;

                                        //Radar dots are always tinted by allegiance, targeted or not.
                                        Image radarDotImage = hud.radarTargets[radarNumber].GetComponent<Image>();

                                        if (radarDotImage != null)
                                        {
                                            string dotRelation = TargetRelation(hud, TargetObjectAllegiance(ship));
                                            Color dotColor = RelationTintColor(dotRelation);
                                            radarDotImage.color = dotColor;
                                            LogTintChange(ref lastDotLog, "RadarDot", dotRelation, dotColor);
                                        }

                                        //This activates the target braces
                                        if (playerTarget != null)
                                        {
                                            if (ship == hud.mainShip.targetingSystem.target)
                                            {
                                                hud.radarTargetSelected.SetActive(true);
                                                hud.radarTargetSelected.transform.SetParent(radar.transform);
                                                hud.radarTargetSelected.transform.localPosition = radarPosition;

                                                Image selectedMarker = hud.radarTargetSelected.GetComponent<Image>();

                                                if (selectedMarker != null)
                                                {
                                                    string selRelation = TargetRelation(hud, TargetObjectAllegiance(ship));
                                                    Color selColor = RelationTintColor(selRelation);
                                                    selectedMarker.color = selColor;
                                                    LogTintChange(ref lastDotLog, "RadarSelected", selRelation, selColor);
                                                }
                                            }
                                        }
                                        else
                                        {
                                            hud.radarTargetSelected.SetActive(false);
                                        }

                                    }

                                    //This moves onto the next radar dot
                                    if (radarNumber >= hud.scene.objectPool.Count - 1)
                                    {
                                        radarNumber = 0;
                                    }
                                    else
                                    {
                                        radarNumber = radarNumber + 1;
                                    }
                                }
                            }
                        }
                    }
                }
            }
        }
    }

    //This displays the ship meters
    public static void DisplayEnergyManagementMeters(Hud hud)
    {
        Slider shieldSlider = FindSlider("ShieldPower");
        Slider engineSlider = FindSlider("EnginePower");
        Slider laserSlider = FindSlider("LaserPower");
        Slider WEPSlider = FindSlider("WEPPower");
        Slider laserChargeSlider = FindSlider("LaserCharge");

        if (shieldSlider != null & hud.mainShip != null & Time.timeScale != 0)
        {
            shieldSlider.value = hud.mainShip.energyManagementSystem.shieldPower;
        }

        if (engineSlider != null & hud.mainShip != null & Time.timeScale != 0)
        {
            engineSlider.value = hud.mainShip.energyManagementSystem.enginePower;
        }

        if (laserSlider != null & hud.mainShip != null & Time.timeScale != 0)
        {
            laserSlider.value = hud.mainShip.energyManagementSystem.energyWeaponPower;
        }

        if (WEPSlider != null & hud.mainShip != null & Time.timeScale != 0)
        {
            WEPSlider.value = hud.mainShip.energyManagementSystem.wepLevel;
        }

        if (laserChargeSlider != null & hud.mainShip != null & Time.timeScale != 0)
        {
            laserChargeSlider.value = hud.mainShip.energyManagementSystem.energyWeaponCharge;
        }

        if (hud != null && hud.mainShip != null && hud.mainShip.energyManagementSystem != null && Time.timeScale != 0)
        {
            CacheSystemPowerBars(hud);

            EnergyManagementSystem energy = hud.mainShip.energyManagementSystem;
            if (hud.enginePowerBar != null) hud.enginePowerBar.fillAmount = Mathf.Clamp01(energy.enginePower / 100f);
            if (hud.laserPowerBar != null) hud.laserPowerBar.fillAmount = Mathf.Clamp01(energy.energyWeaponPower / 100f);
            if (hud.shieldPowerBar != null) hud.shieldPowerBar.fillAmount = Mathf.Clamp01(energy.shieldPower / 100f);
            if (hud.wepPowerBar != null) hud.wepPowerBar.fillAmount = Mathf.Clamp01(energy.wepLevel / 100f);
        }
    }

    private static void CacheSystemPowerBars(Hud hud)
    {
        Transform panel = hud.transform.Find("Hud/EnergyManagement");
        if (panel == null)
        {
            return;
        }

        if (hud.enginePowerBar == null)
        {
            Transform fill = panel.Find("EngineRow/GaugeFill");
            hud.enginePowerBar = fill != null ? fill.GetComponent<Image>() : null;
        }

        if (hud.laserPowerBar == null)
        {
            Transform fill = panel.Find("LaserRow/GaugeFill");
            hud.laserPowerBar = fill != null ? fill.GetComponent<Image>() : null;
        }

        if (hud.shieldPowerBar == null)
        {
            Transform fill = panel.Find("ShieldRow/GaugeFill");
            hud.shieldPowerBar = fill != null ? fill.GetComponent<Image>() : null;
        }

        if (hud.wepPowerBar == null)
        {
            Transform fill = panel.Find("WEPRow/GaugeFill");
            hud.wepPowerBar = fill != null ? fill.GetComponent<Image>() : null;
        }

        if (hud.throttleStatusBar == null)
        {
            Transform fill = panel.Find("ThrottleStatusRow/GaugeFill");
            hud.throttleStatusBar = fill != null ? fill.GetComponent<Image>() : null;
        }

    }

    // Updates the segmented semicircle gauges flanking the flight reticle.
    public static void DisplayReticleGauges(Hud hud)
    {
        if (hud == null || hud.mainShip == null || hud.mainShip.flightControlSystem_Small == null)
        {
            return;
        }

        if (hud.speedGaugeFill == null || hud.laserGaugeFill == null)
        {
            // Resolve directly from the prefab hierarchy rather than relying on
            // DisplayCrosshair having run first; this also works while paused.
            Transform gaugeRoot = hud.transform.Find("Hud/Crosshair/ReticleGauges");
            if (gaugeRoot != null)
            {
                Transform speedGauge = gaugeRoot.Find("SpeedGauge");
                Transform laserGauge = gaugeRoot.Find("LaserGauge");

                if (speedGauge != null)
                {
                    Transform fill = speedGauge.Find("GaugeFill");
                    hud.speedGaugeFill = fill != null ? fill.GetComponent<Image>() : null;
                    hud.speedArcReadout = speedGauge.Find("SpeedReadout") != null
                        ? speedGauge.Find("SpeedReadout").GetComponent<Text>()
                        : null;
                }

                if (laserGauge != null)
                {
                    Transform fill = laserGauge.Find("GaugeFill");
                    hud.laserGaugeFill = fill != null ? fill.GetComponent<Image>() : null;
                    hud.laserArcReadout = laserGauge.Find("LaserReadout") != null
                        ? laserGauge.Find("LaserReadout").GetComponent<Text>()
                        : null;
                }
            }
        }

        if (hud.speedGaugeFill == null || hud.laserGaugeFill == null)
        {
            return;
        }

        Ship ship = hud.mainShip;
        FlightControlSystem_Small flight = ship.flightControlSystem_Small;
        Rigidbody shipRigidbody = flight.shipRigidbody != null ? flight.shipRigidbody : ship.GetComponent<Rigidbody>();
        float currentSpeedKmh = shipRigidbody != null ? shipRigidbody.linearVelocity.magnitude * 3.6f : 0f;

        float maxSpeedRating = Mathf.Max(ship.speedRating, 1f);
        EnergyManagementSystem energy = ship.energyManagementSystem;
        if (energy != null)
        {
            bool enginePowerMode = energy.powerMode == "reset" || energy.powerMode == "engines";
            if (enginePowerMode && flight.thrustInput > 0f && energy.wepLevel > 1f)
            {
                maxSpeedRating = Mathf.Max(ship.speedRating + ship.wepRating, 1f);
            }
            else if (energy.powerMode == "lasers" || energy.powerMode == "shields")
            {
                maxSpeedRating = Mathf.Max(ship.speedRating * 0.75f, 1f);
            }
        }

        if (ship.wingSystems != null
            && ship.wingSystems.wingsOpen == false
            && WingSystemFunctions.HasMovableWings(ship.wingSystems) == true)
        {
            maxSpeedRating *= 1.3f;
        }

        float maxSpeedKmh = Mathf.Max(maxSpeedRating * 3.6f, 1f);
        float speedFraction = Mathf.Clamp01(currentSpeedKmh / maxSpeedKmh);
        hud.speedGaugeFill.fillAmount = speedFraction;

        float laserCharge = energy != null ? Mathf.Max(energy.energyWeaponCharge, 0f) : 0f;
        float laserCapacity = GetLaserChargeCapacity(energy);
        float laserChargeFraction = Mathf.Clamp01(laserCharge / laserCapacity);

        WeaponManagement weapons = ship.weaponManagement;
        string weaponLabel = "LSR";
        bool isTorpedoWeapon = false;
        if (weapons != null)
        {
            if (weapons.weaponType == "ion")
            {
                weaponLabel = "ION";
            }
            else if (weapons.weaponType == "plasma")
            {
                weaponLabel = "PLS";
            }
            else if (weapons.weaponType == "torpedos" || weapons.weaponType == "torpedoes")
            {
                weaponLabel = "TRP";
                isTorpedoWeapon = true;
            }
        }

        if (isTorpedoWeapon)
        {
            int torpedoCount = weapons != null && weapons.torpedoTubes != null
                ? Mathf.RoundToInt(weapons.torpedoTubes.torpedoNumber)
                : 0;
            hud.laserGaugeFill.fillAmount = torpedoCount > 0 ? 1f : 0f;

            if (hud.laserArcReadout != null)
            {
                hud.laserArcReadout.text = "TRP\n" + Mathf.Clamp(torpedoCount, 0, 999).ToString("00");
            }
        }
        else
        {
            hud.laserGaugeFill.fillAmount = laserChargeFraction;

            if (hud.laserArcReadout != null)
            {
                hud.laserArcReadout.text = laserChargeFraction >= 0.99f
                    ? weaponLabel + "\nREADY"
                    : weaponLabel + "\n" + Mathf.RoundToInt(laserChargeFraction * 100f).ToString("00") + "%";
            }
        }

        if (hud.speedArcReadout != null)
        {
            float currentSpeedMs = currentSpeedKmh / 3.6f;
            hud.speedArcReadout.text = "SPD\n" + Mathf.RoundToInt(currentSpeedMs).ToString("000") + " M/S";
        }
    }

    private static float GetLaserChargeCapacity(EnergyManagementSystem energy)
    {
        if (energy == null || energy.energyWeaponPower < 50f)
        {
            return 25f;
        }

        return energy.energyWeaponPower == 50f ? 50f : 100f;
    }

    //This displays all possible tagets on the heads up display
    public static void DisplayTargets(Hud hud)
    {
        if (hud.scene == null)
        {
            hud.scene = SceneFunctions.GetScene();
        }

        if (hud.mainCamera == null)
        {
            OGCamera ogCamera = OGCameraFunctions.GetOGCamera();

            if (ogCamera != null)
            {
                hud.mainCamera = ogCamera.mainCamera.GetComponent<Camera>();
            }           
        }

        if (Time.timeScale != 0)
        {
            GameObject playerTarget = null;

            if (hud.mainShip != null)
            {
                playerTarget = hud.mainShip.targetingSystem.target;
            }

            int targetNumber = 0;

            if (hud.target == null)
            {
                hud.target = GameObject.Find("Target");
                hud.target.SetActive(false);
            }

            if (hud.targets == null)
            {
                hud.targets = new List<GameObject>();
            }

            if (hud.targetSelected == null)
            {
                hud.targetSelected = GameObject.Find("TargetSelected");
            }

            if (hud.targetSelected != null & hud.scene.objectPool != null & hud.targets != null)
            {
                //This generates the radar icons
                if (hud.radarTargets.Count <= hud.scene.objectPool.Count)
                {
                    var clone = GameObject.Instantiate(hud.target) as GameObject;
                    clone.transform.SetParent(hud.transform);
                    clone.transform.localScale = Vector3.one;
                    hud.targets.Add(clone);
                }
                else if (hud.targets.Count > hud.scene.objectPool.Count)
                {
                    //This clears the radar dots when there are too many
                    foreach (GameObject targetTemp in hud.targets)
                    {
                        GameObject.Destroy(targetTemp);
                    }

                    hud.targets.Clear();
                }

                //This cycles through all the ships in the list
                foreach (GameObject target in hud.scene.objectPool)
                {
                    if (target != null)
                    {
                        GameObject mainShip = hud.scene.mainShip;

                        if (mainShip != null)
                        {
                            //This gets the vector3 of the target
                            Vector3 targetPositionRadar = target.transform.position - mainShip.transform.position;

                            Vector3 screenPosition = hud.mainCamera.WorldToScreenPoint(target.transform.position);

                            bool isVisible = IsInCameraView(hud.mainCamera, target.GetComponentInChildren<Renderer>());
                               
                            //Activates the dots
                            if (targetNumber < hud.targets.Count)
                            {
                                if (target.activeSelf == false || isVisible == false || target == playerTarget || target == mainShip.gameObject)
                                {
                                    hud.targets[targetNumber].SetActive(false);
                                }
                                else
                                {
                                    hud.targets[targetNumber].SetActive(true);
                                }

                                hud.targets[targetNumber].transform.position = new Vector2(screenPosition.x, screenPosition.y);

                                //Target braces are always tinted by allegiance, selected or not.
                                Image braceImage = hud.targets[targetNumber].GetComponent<Image>();

                                if (braceImage != null)
                                {
                                    string braceRelation = TargetRelation(hud, TargetObjectAllegiance(target));
                                    Color braceColor = RelationTintColor(braceRelation);
                                    braceImage.color = braceColor;
                                    LogTintChange(ref lastBraceLog, "Braces", braceRelation, braceColor);
                                }

                                //This activates the target braces
                                if (playerTarget != null)
                                {
                                    if (target == playerTarget & isVisible == true)
                                    {
                                        hud.targetSelected.SetActive(true);
                                        hud.targetSelected.transform.SetParent(hud.transform);
                                        hud.targetSelected.transform.position = new Vector2(screenPosition.x, screenPosition.y);

                                        Image selectedBraces = hud.targetSelected.GetComponent<Image>();

                                        if (selectedBraces != null)
                                        {
                                            string sbRelation = TargetRelation(hud, TargetObjectAllegiance(target));
                                            Color sbColor = RelationTintColor(sbRelation);
                                            selectedBraces.color = sbColor;
                                            LogTintChange(ref lastBraceLog, "BracesSelected", sbRelation, sbColor);
                                        }
                                    }
                                }
                                else
                                {
                                    hud.targetSelected.SetActive(false);
                                }

                            }

                            //This moves onto the next radar dot
                            if (targetNumber >= hud.scene.objectPool.Count)
                            {
                                targetNumber = 0;
                            }
                            else
                            {
                                targetNumber = targetNumber + 1;
                            }
                        }
                    }
                    else
                    {
                        hud.targets[targetNumber].SetActive(false);
                    }

                    //This disables the selected target
                    if (playerTarget == null)
                    {
                        hud.targetSelected.SetActive(false);
                    }
                    else
                    {
                        bool isVisible = IsInCameraView(hud.mainCamera, playerTarget.GetComponentInChildren<Renderer>());

                        if (isVisible == false)
                        {
                            hud.targetSelected.SetActive(false);
                        }
                    }
                }
            }
        }
    }

    //This drives the separate lock and autoaim states. Only ordnance (torpedoes,
    //missiles, bombs) tints the reticle; lasers leave its original texture untouched.
    public static void DisplayCrosshair(Hud hud)
    {
        if (hud == null || Time.timeScale == 0)
        {
            return;
        }

        if (hud.crosshair == null)
        {
            hud.crosshair = FindCanvasGroupExact(hud, "Crosshair");
        }

        if (hud.crosshairLocked == null)
        {
            hud.crosshairLocked = FindCanvasGroupExact(hud, "Crosshair_Locked");
        }

        if (hud.autoaim == null)
        {
            hud.autoaim = FindCanvasGroupExact(hud, "Autoaim");
        }

        if (hud.crosshair == null)
        {
            return;
        }

        if (hud.crosshairImage == null)
        {
            hud.crosshairImage = hud.crosshair.GetComponent<Image>();
        }

        if (hud.crosshairLockedImage == null && hud.crosshairLocked != null)
        {
            hud.crosshairLockedImage = hud.crosshairLocked.GetComponent<Image>();
        }

        EnsureAutoaimLabel(hud);

        Ship ship = hud.mainShip;
        bool ordnanceSelected = false;
        bool lockingOn = false;
        bool lockedOn = false;

        if (ship != null && ship.weaponManagement != null)
        {
            ordnanceSelected = IsOrdnanceWeapon(ship.weaponManagement.weaponType);

            if (ordnanceSelected && ship.torpedoSystem != null)
            {
                lockingOn = ship.torpedoSystem.torpedoLockingOn && !ship.torpedoSystem.torpedoLockedOn;
                lockedOn = ship.torpedoSystem.torpedoLockedOn;
            }
        }

        //The normal crosshair keeps its original colour. Only ordnance turns it red:
        //it pulses while acquiring and stays solid once the lock is complete.
        float lockBlink = 0f;

        if (lockingOn)
        {
            lockBlink = Mathf.PingPong(Time.time * 4f, 1f);
        }

        Color crosshairColor = Color.white;
        float crosshairAlpha = 1f;

        if (lockedOn)
        {
            crosshairColor = CrosshairLockedColor;
        }
        else if (lockingOn)
        {
            crosshairColor = Color.Lerp(Color.white, CrosshairLockedColor, lockBlink);
            crosshairAlpha = 0.85f;
        }

        if (hud.crosshairImage != null)
        {
            hud.crosshairImage.color = crosshairColor;
        }

        hud.crosshair.alpha = crosshairAlpha;

        //The locked reticle is only for ordnance. It blinks while acquiring and
        //stays solid once the lock is complete.
        if (hud.crosshairLocked != null)
        {
            if (lockedOn)
            {
                hud.crosshairLocked.alpha = 1f;
            }
            else if (lockingOn)
            {
                hud.crosshairLocked.alpha = Mathf.Lerp(0.15f, 1f, lockBlink);
            }
            else
            {
                hud.crosshairLocked.alpha = 0f;
            }

            if (hud.crosshairLockedImage != null)
            {
                hud.crosshairLockedImage.color = CrosshairLockedColor;
            }
        }

        //Autoaim is a separate state from the reticle. The old ring texture stays
        //hidden; a small AUTO label shows the state instead.
        bool autoaimOn = ship != null && ship.targetingSystem != null && ship.targetingSystem.autoaim;
        bool autoaimAssisting = false;

        if (autoaimOn)
        {
            TargetingSystem targetingSystem = ship.targetingSystem;
            autoaimAssisting = targetingSystem.target != null
                && targetingSystem.targetRigidbody != null
                && targetingSystem.targetForward > 0.995f
                && targetingSystem.targetLargeShip == null;
        }

        if (hud.autoaim != null)
        {
            hud.autoaim.alpha = 0f;
        }

        if (hud.autoaimLabel != null)
        {
            hud.autoaimLabel.text = "AUTO";

            Color labelColor = AutoaimLabelColor;
            labelColor.a = autoaimOn ? (autoaimAssisting ? 0.85f : 0.35f) : 0f;
            hud.autoaimLabel.color = labelColor;
        }

        //Gun convergence reticle (ported from Hud_Old.DisplayReticule):
        //in thirdperson the guns converge at interceptDistance (or 500m with
        //no target), so project that world point to screen. In cockpit view
        //it stays centred.
        if (hud.mainCamera == null)
        {
            OGCamera ogCam = OGCameraFunctions.GetOGCamera();

            if (ogCam != null && ogCam.mainCamera != null)
            {
                hud.mainCamera = ogCam.mainCamera.GetComponent<Camera>();
            }
        }

        if (ship != null && hud.mainCamera != null)
        {
            string viewType = "thirdperson";

            OGCamera ogCam = OGCameraFunctions.GetOGCamera();

            if (ogCam != null && string.IsNullOrEmpty(ogCam.viewType) == false)
            {
                viewType = ogCam.viewType;
            }

            if (viewType == "thirdperson")
            {
                float gunDistance = 500f;

                if (ship.targetingSystem != null)
                {
                    if (ship.targetingSystem.target != null)
                    {
                        gunDistance = ship.targetingSystem.interceptDistance;
                    }
                    else
                    {
                        gunDistance = 500f;
                    }
                }

                Vector3 reticuleWorld = ship.transform.position + (ship.transform.forward * gunDistance);
                Vector3 screenPosition = hud.mainCamera.WorldToScreenPoint(reticuleWorld);
                hud.crosshair.transform.position = new Vector2(screenPosition.x, screenPosition.y);

                if (hud.crosshairLocked != null)
                {
                    hud.crosshairLocked.transform.position = new Vector2(screenPosition.x, screenPosition.y);
                }
            }
            else
            {
                hud.crosshair.transform.localPosition = new Vector2(0f, 0f);

                if (hud.crosshairLocked != null)
                {
                    hud.crosshairLocked.transform.localPosition = new Vector2(0f, 0f);
                }
            }
        }
    }

    //Torpedoes, missiles and bombs are the ordnance types that can show a lock reticle.
    private static bool IsOrdnanceWeapon(string weaponType)
    {
        return weaponType == "torpedos" || weaponType == "missiles" || weaponType == "bombs";
    }

    //This displays an arrow on the screen edge pointing to the target when it is offscreen.
    //Ported from Hud_Old.DisplaySelectionBraces (DirectionArrow); the old HUD is no longer instantiated.
    public static void DisplayTargetArrow(Hud hud)
    {
        if (hud.mainShip == null)
        {
            return;
        }

        if (hud.mainCamera == null)
        {
            OGCamera ogCamera = OGCameraFunctions.GetOGCamera();

            if (ogCamera != null)
            {
                hud.mainCamera = ogCamera.mainCamera.GetComponent<Camera>();
            }
        }

        if (hud.arrowTarget == null)
        {
            hud.arrowTarget = GameObject.Find("Arrow_Target");

            if (hud.arrowTarget != null)
            {
                hud.arrowTarget.SetActive(false);
            }
        }

        if (hud.arrowTarget == null || hud.mainCamera == null || Time.timeScale == 0)
        {
            return;
        }

        GameObject target = null;

        if (hud.mainShip.targetingSystem != null)
        {
            target = hud.mainShip.targetingSystem.target;
        }

        GameObject mainShip = hud.mainShip.gameObject;

        if (target == null || target.activeSelf == false)
        {
            hud.arrowTarget.SetActive(false);
            return;
        }

        Renderer targetRenderer = target.GetComponentInChildren<Renderer>();
        Vector3 toTarget = target.transform.position - mainShip.transform.position;

        if (toTarget.sqrMagnitude < 0.001f)
        {
            hud.arrowTarget.SetActive(false);
            return;
        }

        float forward = Vector3.Dot(mainShip.transform.forward, toTarget.normalized);
        bool visible = targetRenderer != null && IsInCameraView(hud.mainCamera, targetRenderer) && forward > 0;

        if (visible)
        {
            hud.arrowTarget.SetActive(false);
            return;
        }

        hud.arrowTarget.SetActive(true);

        if (hud.arrowCanvasGroup == null)
        {
            hud.arrowCanvasGroup = hud.arrowTarget.GetComponent<CanvasGroup>();
        }

        // The arrow ships with a CanvasGroup at alpha 0 in the prefab; enable it explicitly.
        if (hud.arrowCanvasGroup != null)
        {
            hud.arrowCanvasGroup.alpha = 1f;
        }

        //Edge arrow follows the selected target's relation colour.
        if (hud.arrowTargetImage == null)
        {
            hud.arrowTargetImage = hud.arrowTarget.GetComponent<Image>();
        }

        if (hud.arrowTargetImage != null)
        {
            string arrowRelation = TargetRelation(hud, TargetObjectAllegiance(target));
            Color arrowColor = RelationTintColor(arrowRelation);
            hud.arrowTargetImage.color = arrowColor;
            LogTintChange(ref lastArrowLog, "EdgeArrow", arrowRelation, arrowColor);
        }

        float up = Vector3.Dot(mainShip.transform.up, toTarget.normalized);
        float right = Vector3.Dot(mainShip.transform.right, toTarget.normalized);

        // The Hud root is a centered 100x100 rect, so use the root canvas size for the edges.
        Canvas hudCanvas = hud.GetComponentInParent<Canvas>();
        RectTransform canvasRect = hudCanvas != null ? hudCanvas.rootCanvas.transform as RectTransform : null;
        float screenWidth = canvasRect != null ? canvasRect.rect.width : Screen.width;
        float screenHeight = canvasRect != null ? canvasRect.rect.height : Screen.height;

        float previousArrowRotation = hud.arrowPreviousRotation;
        float arrowTargetRotation = hud.arrowTargetRotation;
        float arrowLerpTime = hud.arrowLerpTime;

        arrowLerpTime += 5f * Time.deltaTime;
        float arrowRotation = Mathf.Lerp(previousArrowRotation, arrowTargetRotation, Mathf.Min(1f, arrowLerpTime));
        hud.arrowTarget.transform.localRotation = Quaternion.Euler(0, 0, arrowRotation);

        if (right > 0)
        {
            if (up > 0.5f)
            {
                hud.arrowTarget.transform.localPosition = new Vector2((screenWidth / 2f) * ((0.5f - (up - 0.5f)) * 2f), screenHeight / 2f);

                if (arrowTargetRotation != -90)
                {
                    previousArrowRotation = arrowRotation;
                    arrowTargetRotation = -90;
                    arrowLerpTime = 0;
                }
            }
            else if (up < 0.5f & up > 0f)
            {
                hud.arrowTarget.transform.localPosition = new Vector2(screenWidth / 2f, (screenHeight / 2f) * up * 2f);

                if (arrowTargetRotation != -90)
                {
                    previousArrowRotation = arrowRotation;
                    arrowTargetRotation = -90;
                    arrowLerpTime = 0;
                }
            }
            else if (up < 0f & up > -0.5f)
            {
                hud.arrowTarget.transform.localPosition = new Vector2(screenWidth / 2f, (screenHeight / 2f) * up * 2f);

                if (arrowTargetRotation != -180)
                {
                    previousArrowRotation = arrowRotation;
                    arrowTargetRotation = -180;
                    arrowLerpTime = 0;
                }
            }
            else if (up < -0.5f)
            {
                hud.arrowTarget.transform.localPosition = new Vector2((screenWidth / 2f) * ((0.5f + (up + 0.5f)) * 2f), -screenHeight / 2f);

                if (arrowTargetRotation != -180)
                {
                    previousArrowRotation = arrowRotation;
                    arrowTargetRotation = -180;
                    arrowLerpTime = 0;
                }
            }
        }
        else
        {
            if (up > 0.5f)
            {
                hud.arrowTarget.transform.localPosition = new Vector2((screenWidth / 2f) * ((0.5f - (up - 0.5f)) * -2f), screenHeight / 2f);

                if (arrowTargetRotation != 0)
                {
                    previousArrowRotation = arrowRotation;
                    arrowTargetRotation = 0;
                    arrowLerpTime = 0;
                }
            }
            else if (up < 0.5f & up > 0f)
            {
                hud.arrowTarget.transform.localPosition = new Vector2(-screenWidth / 2f, (screenHeight / 2f) * up * 2f);

                if (arrowTargetRotation != 0)
                {
                    previousArrowRotation = arrowRotation;
                    arrowTargetRotation = 0;
                    arrowLerpTime = 0;
                }
            }
            else if (up < 0f & up > -0.5f)
            {
                hud.arrowTarget.transform.localPosition = new Vector2(-screenWidth / 2f, (screenHeight / 2f) * up * 2f);

                if (arrowTargetRotation != -270)
                {
                    previousArrowRotation = arrowRotation;
                    arrowTargetRotation = -270;
                    arrowLerpTime = 0;
                }
            }
            else if (up < -0.5f)
            {
                hud.arrowTarget.transform.localPosition = new Vector2((screenWidth / 2f) * ((0.5f + (up + 0.5f)) * -2f), -screenHeight / 2f);

                if (arrowTargetRotation != -270)
                {
                    previousArrowRotation = arrowRotation;
                    arrowTargetRotation = -270;
                    arrowLerpTime = 0;
                }
            }
        }

        hud.arrowPreviousRotation = previousArrowRotation;
        hud.arrowTargetRotation = arrowTargetRotation;
        hud.arrowLerpTime = arrowLerpTime;
    }

    //Writes the distance to the selected target with units (M under 1 km,
    //KM above) so the TargetDisplay readout is unambiguous at any range.
    private static void SetTargetDistanceText(Text targetDistance_text, float distance)
    {
        if (targetDistance_text == null)
        {
            return;
        }

        if (distance >= 1000f)
        {
            targetDistance_text.text = (distance / 1000f).ToString("0.0") + " KM";
        }
        else
        {
            targetDistance_text.text = Mathf.RoundToInt(distance).ToString() + " M";
        }
    }

    //This displays target information
    public static void DisplayTargetInformation(Hud hud)
    {
        if (hud.mainShip != null)
        {
            Ship targetShip = hud.mainShip.targetingSystem.targetShip;
            Ship targetLargeShip = hud.mainShip.targetingSystem.targetLargeShip;
            GameObject target = hud.mainShip.targetingSystem.target;

            //Get references (missing widgets are tolerated: the rest still updates)
            Text targetName_text = FindText("TargetShipName");
            Text targetCargo_text = FindText("TargetShipCargo");
            Text targetDistance_text = FindText("TargetDistance");
            Text targetShipDistance_text = FindText("TargetShipDistance");
            Text targetStats_text = FindText("TargetShipStats");
            Text targetFaction_text = FindText("TargetShipFaction");

            Slider targetShield = FindSlider("TargetShield");
            Slider targetHull = FindSlider("TargetHull");
            Slider targetSystems = FindSlider("TargetSystems");

            if (hud.targetFrame == null)
            {
                Transform frame = hud.transform.Find("Hud/TargetDisplay");

                if (frame != null)
                {
                    hud.targetFrame = frame.GetComponent<Image>();
                }
            }

            //Set information
            if (targetShip != null)
            {
                if (targetName_text != null) targetName_text.text = targetShip.name.ToUpper();
                if (targetCargo_text != null) targetCargo_text.text = targetShip.cargo.ToUpper();
                SetTargetDistanceText(targetDistance_text, hud.mainShip.targetingSystem.targetDistance);
                SetTargetDistanceText(targetShipDistance_text, hud.mainShip.targetingSystem.targetDistance);
                SetTargetFrame(hud, TargetRelation(hud, targetShip.allegiance));
                if (targetFaction_text != null) targetFaction_text.text = targetShip.allegiance.ToUpper();

                // Large ships now arrive through the Ship branch too: their
                // levels live on FlightControlSystem_Large, not on an
                // EnergyManagementSystem (small ships only).
                FlightControlSystem_Large targetFlight = targetShip.flightControlSystem_Large;
                float targetShieldLevel = targetShip.energyManagementSystem != null ? targetShip.energyManagementSystem.shieldLevel : (targetFlight != null ? targetFlight.shieldLevel : 0f);
                float targetHullLevel = targetShip.energyManagementSystem != null ? targetShip.energyManagementSystem.hullLevel : (targetFlight != null ? targetFlight.hullLevel : 0f);
                float targetSystemsLevel = targetShip.energyManagementSystem != null ? targetShip.energyManagementSystem.systemsLevel : (targetFlight != null ? targetFlight.systemsLevel : 0f);

                if (targetShield != null)
                {
                    targetShield.maxValue = Mathf.Max(targetShip.shieldRating, 1);
                    targetShield.value = targetShieldLevel;
                }

                if (targetHull != null)
                {
                    targetHull.maxValue = Mathf.Max(targetShip.hullRating, 1);
                    targetHull.value = targetHullLevel;
                }

                if (targetSystems != null)
                {
                    targetSystems.maxValue = Mathf.Max(targetShip.systemsRating, 1);
                    targetSystems.value = targetSystemsLevel;
                }

                //This updates the holographic stats text with the real target levels
                if (targetStats_text != null)
                {
                    targetStats_text.text = "SHD " + targetShieldLevel.ToString("000") + " HULL " + targetHullLevel.ToString("000") + " SYS " + targetSystemsLevel.ToString("000");
                }
            }
            else if (targetLargeShip != null)
            {
                FlightControlSystem_Large largeFlight = targetLargeShip.flightControlSystem_Large;
                float largeShieldLevel = largeFlight != null ? largeFlight.shieldLevel : 0f;
                float largeHullLevel = largeFlight != null ? largeFlight.hullLevel : 0f;
                float largeSystemsLevel = largeFlight != null ? largeFlight.systemsLevel : 0f;

                //Large ships (stations, buoys, capitals) also need the distance readout.
                if (targetName_text != null) targetName_text.text = targetLargeShip.name.ToUpper();
                if (targetCargo_text != null) targetCargo_text.text = targetLargeShip.cargo.ToUpper();
                SetTargetDistanceText(targetDistance_text, hud.mainShip.targetingSystem.targetDistance);
                SetTargetDistanceText(targetShipDistance_text, hud.mainShip.targetingSystem.targetDistance);
                SetTargetFrame(hud, TargetRelation(hud, targetLargeShip.allegiance));
                if (targetFaction_text != null) targetFaction_text.text = targetLargeShip.allegiance.ToUpper();

                if (targetShield != null)
                {
                    targetShield.maxValue = Mathf.Max(targetLargeShip.shieldRating, 1);
                    targetShield.value = largeShieldLevel;
                }

                if (targetHull != null)
                {
                    targetHull.maxValue = Mathf.Max(targetLargeShip.hullRating, 1);
                    targetHull.value = largeHullLevel;
                }

                if (targetSystems != null)
                {
                    targetSystems.maxValue = Mathf.Max(targetLargeShip.systemsRating, 1);
                    targetSystems.value = largeSystemsLevel;
                }

                //This updates the holographic stats text with the real target levels
                if (targetStats_text != null)
                {
                    targetStats_text.text = "SHD " + largeShieldLevel.ToString("000") + " HULL " + largeHullLevel.ToString("000") + " SYS " + largeSystemsLevel.ToString("000");
                }
            }
            else if (target != null && target.activeSelf == true)
            {
                //Static props have no ship components: at least show name and distance.
                if (targetName_text != null) targetName_text.text = target.name.ToUpper();
                if (targetCargo_text != null) targetCargo_text.text = "";
                SetTargetDistanceText(targetDistance_text, hud.mainShip.targetingSystem.targetDistance);
                SetTargetDistanceText(targetShipDistance_text, hud.mainShip.targetingSystem.targetDistance);
                //Static props carry no allegiance: neutral frame.
                SetTargetFrame(hud, "neutral");
                if (targetFaction_text != null) targetFaction_text.text = "--";

                if (targetShield != null) targetShield.value = 0;
                if (targetHull != null) targetHull.value = 0;
                if (targetSystems != null) targetSystems.value = 0;

                if (targetStats_text != null)
                {
                    targetStats_text.text = "SHD --- HULL --- SYS ---";
                }
            }
            else
            {
                if (targetName_text != null) targetName_text.text = "";
                if (targetCargo_text != null) targetCargo_text.text = "";
                if (targetDistance_text != null) targetDistance_text.text = "----";
                if (targetShipDistance_text != null) targetShipDistance_text.text = "----";

                //No target: neutral frame.
                SetTargetFrame(hud, "neutral");
                if (targetFaction_text != null) targetFaction_text.text = "";

                if (targetShield != null) targetShield.value = 0;
                if (targetHull != null) targetHull.value = 0;
                if (targetSystems != null) targetSystems.value = 0;

                if (targetStats_text != null)
                {
                    targetStats_text.text = "";
                }
            }
        }
    }

    //This displays the intercept point
    public static void DisplayInterceptPoint(Hud hud)
    {
        CanvasGroup interceptPoint = FindCanvasGroup("InterceptPoint");

        if (Time.timeScale != 0)
        {
            GameObject interceptPointGO = interceptPoint.gameObject;

            if (interceptPointGO != null)
            {
                interceptPointGO.SetActive(false);
            }

            if (hud.mainCamera == null)
            {
                OGCamera ogCamera = OGCameraFunctions.GetOGCamera();

                if (ogCamera != null)
                {
                    hud.mainCamera = ogCamera.mainCamera.GetComponent<Camera>();
                }
            }

            if (hud.mainCamera != null)
            {
                if (hud.mainShip != null & interceptPointGO != null)
                {
                    if (hud.mainShip.targetingSystem.target != null)
                    {
                        if (hud.mainShip.targetingSystem.target.activeSelf != false & hud.mainShip.targetingSystem.targetRigidbody != null & hud.mainShip.targetingSystem.targetShip != null)
                        {
                            GameObject target = hud.mainShip.targetingSystem.target;
                            GameObject mainShip = hud.mainShip.gameObject;

                            //This gets the intercept point
                            Vector3 interceptPosition = GameObjectUtils.CalculateInterceptPoint(mainShip.transform.position, target.transform.position, hud.mainShip.targetingSystem.targetRigidbody.linearVelocity, 750);

                            //This gets the targets position on the camera
                            Vector3 screenPosition = hud.mainCamera.WorldToScreenPoint(interceptPosition);

                            //This sets key values
                            Vector3 targetPosition = target.transform.position - mainShip.transform.position;
                            float forward = Vector3.Dot(mainShip.transform.forward, targetPosition.normalized);
                            float up = Vector3.Dot(mainShip.transform.up, targetPosition.normalized);
                            float right = Vector3.Dot(mainShip.transform.right, targetPosition.normalized);

                            //This checks that the target is on screen
                            if (target.GetComponentInChildren<Renderer>().isVisible == true & forward > 0)
                            {
                                //This sets the intercept point to active when the target is on screen
                                interceptPointGO.SetActive(true);

                                //This translates that position to the intercept point
                                interceptPointGO.transform.position = new Vector2(screenPosition.x, screenPosition.y);
                            }
                            else
                            {
                                //This sets the intercept point to inactive when the target is behind the camera
                                interceptPointGO.SetActive(false);
                            }
                        }
                    }
                }
            }
        }
    }

    //This displays the intercept point
    public static void DisplayWaypoint(Hud hud)
    {
        // On foot the compass replaces the 3D waypoint marker: skip the work
        // and let GroundCompass keep the Waypoint group hidden.
        if (GroundCharacterController.Instance != null && GroundCharacterController.Instance.IsActive)
        {
            return;
        }

        CanvasGroup waypoint = FindCanvasGroup("Waypoint");

        // During scene/mission preload the HUD exists before its Waypoint
        // group (or before any ship), so bail out instead of throwing.
        if (waypoint == null)
        {
            return;
        }

        if (hud.waypointActive == true & hud.scene != null & hud.mainShip != null)
        {
            GameObject waypointObject = hud.scene.waypointObject;
            Text waypointTitle = FindText("WaypointTitle");
            Text waypointDistance = FindText("WaypointDistance");

            if (Time.timeScale != 0)
            {
                if (hud.mainCamera == null)
                {
                    OGCamera ogCamera = OGCameraFunctions.GetOGCamera();

                    if (ogCamera != null)
                    {
                        hud.mainCamera = ogCamera.mainCamera.GetComponent<Camera>();
                    }
                }

                if (hud.mainCamera != null)
                {
                    GameObject shipGO = hud.mainShip.gameObject;
                    GameObject waypointGO = hud.mainShip.targetingSystem.waypoint;

                    if (shipGO != null & waypointGO != null)
                    {
                        //This gets the distance to the waypoint
                        float distance = Vector3.Distance(waypointGO.transform.position, shipGO.transform.position);
                        waypointDistance.text = (distance / 1000f).ToString("0.000");

                        //This sets the title of the waypoint
                        waypointTitle.text = hud.waypointTitle;

                        //This set the position of the waypoint on the UI
                        Vector3 screenPosition = hud.mainCamera.WorldToScreenPoint(waypointGO.transform.position);
                        waypoint.transform.position = new Vector2(screenPosition.x, screenPosition.y);

                        //bool isVisible = IsInCameraView(hud.mainCamera, waypointGO.GetComponentInChildren<Renderer>());

                        //if (isVisible == true)
                        //{
                        waypoint.gameObject.SetActive(true);

                        //    Debug.Log(" is running 2: " + isVisible);
                        //}
                        //else
                        //{
                        //    waypoint.gameObject.SetActive(false);

                        //    Debug.Log(" is running 3: " + isVisible);
                        //}
                    }
                    else
                    {
                        waypoint.gameObject.SetActive(false);
                    }
                }
            }
        }
        else
        {
            waypoint.gameObject.SetActive(false);
        }
    }

    //Shows "WARNING SHIELDS ARE LOW" only when the current ship's shields
    //are actually low. The prefab ships with the warning visible, so without
    //this it stays on screen forever (reported as "always shows").
    //Shown when shields are below 25% of rating. Ships without shields
    //never show it.
    public static void DisplayShieldWarning(Hud hud)
    {
        CanvasGroup warning = FindCanvasGroup("Warning");

        if (warning == null)
        {
            return;
        }

        bool showWarning = false;

        if (hud != null && hud.mainShip != null
            && hud.mainShip.energyManagementSystem != null
            && Time.timeScale != 0)
        {
            float rating = hud.mainShip.shieldRating;
            float level = hud.mainShip.energyManagementSystem.shieldLevel;

            if (rating > 0f && level < rating * 0.25f)
            {
                showWarning = true;
            }
        }

        //Blink so it reads as a warning instead of static text.
        float alpha = 0f;

        if (showWarning == true)
        {
            alpha = (Mathf.Repeat(Time.unscaledTime, 1f) < 0.6f) ? 1f : 0.15f;
        }

        warning.alpha = alpha;

        if (warning.gameObject.activeSelf != showWarning)
        {
            warning.gameObject.SetActive(showWarning);
        }
    }

    //This updates the ships objectives
    public static void UpdateObjectives(string[] objectives)
    {
        Hud hud = GetHud();

        Text objectivesText = FindText("Objectives");

        if (hud != null)
        {
            //This loads each of the objectives on its own line in the order they appear on the list
            objectivesText.text = "";

            foreach (string objective in objectives)
            {
                objectivesText.text += objective + "\n";
            }
        }
    }

    #endregion

    #region radar ship preview functions

    //This loads the radar camera
    public static void LoadRadarCamera()
    {
        GameObject radarCamera = new GameObject();
        Camera camera = radarCamera.AddComponent<Camera>();
        camera.orthographic = true;
        camera.orthographicSize = 12.5f;
        camera.clearFlags = CameraClearFlags.SolidColor;
        camera.cullingMask = (1 << LayerMask.NameToLayer("radar"));
        Object[] renderTexture = Resources.LoadAll(OGGetAddress.hud, typeof(RenderTexture));
        camera.targetTexture = renderTexture[0] as RenderTexture;
        camera.transform.position = new Vector3(0, 0, -50);
        camera.name = "Radar Camera";
    }

    //Display preview of ship
    public static void DisplayShipPreview(Hud hud)
    {
        if (hud.wireframePool == null)
        {
            hud.wireframePool = new List<GameObject>();
        }

        if (hud.wireframePool != null & hud.mainShip != null & Time.timeScale != 0)
        {
            if (hud.mainShip.targetingSystem.target != null)
            {
                if (hud.mainShip.targetingSystem.target.activeSelf != false)
                {
                    if (hud.wireframeObject == null || hud.wireframeObject.activeSelf == false || !hud.wireframeObject.name.Contains(hud.mainShip.targetingSystem.targetPrefabName))
                    {
                        bool foundShip = false;

                        foreach (GameObject radarObject in hud.wireframePool)
                        {
                            if (radarObject.name == hud.mainShip.targetingSystem.targetPrefabName + "(Clone)")
                            {
                                radarObject.SetActive(true);
                                hud.wireframeObject = radarObject;
                                foundShip = true;
                            }
                            else
                            {
                                radarObject.SetActive(false);
                            }
                        }

                        if (foundShip == false)
                        {
                            foreach (Object ship in hud.scene.shipsPrefabPool)
                            {
                                if (ship.name == hud.mainShip.targetingSystem.targetPrefabName)
                                {
                                    //This instantiates the radar object,sets it to the correct position, sets its layer, scales the object and removes any colliders on the object
                                    GameObject radarObject = GameObject.Instantiate(ship) as GameObject;
                                    hud.wireframePool.Add(radarObject);
                                    radarObject.transform.position = new Vector3(0, 0, 0);
                                    radarObject.layer = LayerMask.NameToLayer("radar");
                                    GameObjectUtils.SetLayerAllChildren(radarObject.transform, 24);
                                    radarObject.SetActive(true);
                                    SceneFunctions.ScaleGameObjectByXYZAxis(radarObject, 10);
                                    GameObjectUtils.RemoveColliders(radarObject);

                                    //This checks the wireframe material is loaded
                                    if (hud.wireframeMaterial == null)
                                    {
                                        Material wireframeMaterial = Resources.Load(OGGetAddress.hud + "wireframe_material") as Material;
                                        hud.wireframeMaterial = wireframeMaterial;
                                    }

                                    //This applies the wireframe material to all objects
                                    if (hud.wireframeMaterial != null)
                                    {
                                        GameObjectUtils.ApplyMaterialToAllMeshes(radarObject, hud.wireframeMaterial);
                                    }

                                    //This creates an anchor for all the radar objects
                                    GameObject radarshipdisplayanchor = GameObject.Find("radarshipdisplayanchor");

                                    if (radarshipdisplayanchor == null)
                                    {
                                        radarshipdisplayanchor = new GameObject("radarshipdisplayanchor");
                                    }

                                    radarObject.transform.SetParent(radarshipdisplayanchor.transform);

                                    //This sets the radar object in the hud
                                    hud.wireframeObject = radarObject;
                                }
                            }
                        }
                    }
                    else
                    {
                        if (hud.wireframeObject != null)
                        {
                            Quaternion relativeRotation = Quaternion.Inverse(hud.mainShip.gameObject.transform.rotation) * hud.mainShip.targetingSystem.target.transform.rotation;
                            hud.wireframeObject.transform.rotation = relativeRotation;
                        }
                    }
                }
                else if (hud.wireframeObject != null)
                {
                    hud.wireframeObject.SetActive(false);
                }
            }
            else if (hud.wireframeObject != null)
            {
                hud.wireframeObject.SetActive(false);
            }
        }

    }

    #endregion

    #region other functions

    //This causes the screen to flash
    public static void ScreenFlash()
    {
        Hud hud = HudFunctions.GetHud();

        CanvasGroup screenFlash = FindCanvasGroup("ScreenFlash");

        Task a = new Task(FlashCanvasGroup(screenFlash, 0.025f));
    }

    //This fades in and out a selected canvas group
    public static void FadeInAndOutChosenCanvas(string canvasGroupName, float displayTime = 5, float minAlpha = 0)
    {
        CanvasGroup canvasGroup = FindCanvasGroup(canvasGroupName);

        if (canvasGroup != null)
        {
            Task a = new Task(FadeInAndOutCanvasGroup(canvasGroup, displayTime, minAlpha));
        }
    }

    #endregion

    #region utils

    //This gets the hud script
    public static Hud GetHud()
    {
        Hud hud = GameObject.FindAnyObjectByType<Hud>();

        return hud;
    }

    //This uses a string to find a specific text box
    public static Text FindText(string textBoxName)
    {
        Hud hud = GameObject.FindAnyObjectByType<Hud>();

        Text text = null;

        if (hud != null)
        {
            if (hud.textBoxes == null)
            {
                hud.textBoxes = new List<Text>();

                Text[] allText = hud.transform.GetComponentsInChildren<Text>(true);

                foreach (Text tempText in allText)
                {
                    hud.textBoxes.Add(tempText);
                }
            }

            if (hud.textBoxes != null)
            {
                foreach (Text tempText in hud.textBoxes.ToArray())
                {
                    if (tempText.name.Contains(textBoxName))
                    {
                        text = tempText;
                        break;
                    }
                }
            }
        }

        return text;
    }

    //This finds a text box whose direct parent has the given name. The InfoButton_*
    //labels all use a Text child named "Text (Legacy)", so FindText cannot target them.
    public static Text FindTextUnderParent(Hud hud, string parentName)
    {
        Text text = null;

        if (hud != null)
        {
            if (hud.textBoxes == null)
            {
                hud.textBoxes = new List<Text>();

                Text[] allText = hud.transform.GetComponentsInChildren<Text>(true);

                foreach (Text tempText in allText)
                {
                    hud.textBoxes.Add(tempText);
                }
            }

            foreach (Text tempText in hud.textBoxes.ToArray())
            {
                if (tempText.transform.parent != null && tempText.transform.parent.name == parentName)
                {
                    text = tempText;
                    break;
                }
            }
        }

        return text;
    }

    //This finds a specific text box by its own GameObject name under a named parent.
    public static Text FindTextByNameUnderParent(Hud hud, string parentName, string textName)
    {
        if (hud == null)
        {
            return null;
        }

        Transform[] allTransforms = hud.transform.GetComponentsInChildren<Transform>(true);
        Transform parent = null;
        foreach (Transform tempTransform in allTransforms)
        {
            if (tempTransform != null && tempTransform.name == parentName)
            {
                parent = tempTransform;
                break;
            }
        }

        if (parent == null)
        {
            return null;
        }

        Text[] texts = parent.GetComponentsInChildren<Text>(true);
        foreach (Text tempText in texts)
        {
            if (tempText != null && tempText.name == textName)
            {
                return tempText;
            }
        }

        return null;
    }

    //This finds a specific canvas group by its exact name (FindCanvasGroup uses Contains,
    //so asking for "Crosshair" can return "Crosshair_Locked" instead).
    public static CanvasGroup FindCanvasGroupExact(Hud hud, string canvasGroupName)
    {
        if (hud == null)
        {
            return null;
        }

        if (hud.canvasGroups == null || hud.canvasGroups.Count == 0)
        {
            hud.canvasGroups = new List<CanvasGroup>();
            CanvasGroup[] allCanvasGroups = hud.transform.GetComponentsInChildren<CanvasGroup>(true);

            foreach (CanvasGroup tempCanvasGroup in allCanvasGroups)
            {
                hud.canvasGroups.Add(tempCanvasGroup);
            }
        }

        foreach (CanvasGroup tempCanvasGroup in hud.canvasGroups)
        {
            if (tempCanvasGroup != null && tempCanvasGroup.name == canvasGroupName)
            {
                return tempCanvasGroup;
            }
        }

        return null;
    }

    //Finds a Text by its exact name. FindText uses Contains, which is too loose here.
    public static Text FindTextExact(Hud hud, string textName)
    {
        if (hud == null)
        {
            return null;
        }

        if (hud.textBoxes == null || hud.textBoxes.Count == 0)
        {
            hud.textBoxes = new List<Text>();
            Text[] allText = hud.transform.GetComponentsInChildren<Text>(true);

            foreach (Text tempText in allText)
            {
                hud.textBoxes.Add(tempText);
            }
        }

        foreach (Text tempText in hud.textBoxes)
        {
            if (tempText != null && tempText.name == textName)
            {
                return tempText;
            }
        }

        return null;
    }

    //The autoaim state used to be a large ring texture. Keep the old object hidden and
    //create a small AUTO text label at runtime instead, so the prefab needs no texture.
    private static void EnsureAutoaimLabel(Hud hud)
    {
        if (hud == null || hud.autoaimLabel != null)
        {
            return;
        }

        hud.autoaimLabel = FindTextExact(hud, "AutoaimLabel");

        if (hud.autoaimLabel != null)
        {
            return;
        }

        Text template = FindTextExact(hud, "HintText");

        if (template == null && hud.textBoxes != null && hud.textBoxes.Count > 0)
        {
            template = hud.textBoxes[0];
        }

        GameObject labelGO = new GameObject("AutoaimLabel", typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
        labelGO.layer = hud.gameObject.layer;

        Transform parent = hud.crosshair != null ? hud.crosshair.transform.parent : hud.transform;
        labelGO.transform.SetParent(parent, false);

        RectTransform rect = labelGO.GetComponent<RectTransform>();
        rect.anchorMin = new Vector2(0.5f, 0.5f);
        rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.anchoredPosition = new Vector2(0f, -55f);
        rect.sizeDelta = new Vector2(100f, 24f);
        rect.localScale = Vector3.one;

        Text label = labelGO.GetComponent<Text>();

        if (template != null)
        {
            label.font = template.font;
            label.material = template.material;
        }
        else
        {
            label.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        }

        label.text = "AUTO";
        label.fontSize = 14;
        label.fontStyle = FontStyle.Bold;
        label.alignment = TextAnchor.MiddleCenter;
        label.horizontalOverflow = HorizontalWrapMode.Overflow;
        label.verticalOverflow = VerticalWrapMode.Overflow;
        label.raycastTarget = false;
        label.color = new Color(AutoaimLabelColor.r, AutoaimLabelColor.g, AutoaimLabelColor.b, 0f);

        hud.autoaimLabel = label;

        if (hud.textBoxes == null)
        {
            hud.textBoxes = new List<Text>();
        }

        if (!hud.textBoxes.Contains(label))
        {
            hud.textBoxes.Add(label);
        }
    }

    //This uses a string to find a specific canvas group
    public static CanvasGroup FindCanvasGroup(string canvasGroupName)
    {
        Hud hud = GameObject.FindAnyObjectByType<Hud>();

        CanvasGroup canvasGroup = null;

        if (hud != null)
        {
            if (hud.canvasGroups == null)
            {
                hud.canvasGroups = new List<CanvasGroup>();

                CanvasGroup[] allCanvasGroups = hud.transform.GetComponentsInChildren<CanvasGroup>(true);

                foreach (CanvasGroup tempCanvasGroup in allCanvasGroups)
                {
                    hud.canvasGroups.Add(tempCanvasGroup);
                }
            }

            if (hud.canvasGroups != null)
            { 
                foreach(CanvasGroup tempCanvasGroup in hud.canvasGroups.ToArray())
                {
                    if (tempCanvasGroup.name.Contains(canvasGroupName))
                    {
                        canvasGroup = tempCanvasGroup;
                        break;
                    }
                }
            }
        }

        return canvasGroup;
    }

    //This uses a string to find a specific slider
    public static Slider FindSlider(string sliderName)
    {
        Hud hud = GameObject.FindAnyObjectByType<Hud>();

        Slider slider = null;

        if (hud != null)
        {
            if (hud.sliders == null)
            {
                hud.sliders = new List<Slider>();

                Slider[] allSliders = hud.transform.GetComponentsInChildren<Slider>(true);

                foreach (Slider tempSlider in allSliders)
                {
                    hud.sliders.Add(tempSlider);
                }
            }

            if (hud.sliders != null)
            {
                foreach (Slider tempSlider in hud.sliders.ToArray())
                {
                    if (tempSlider.name.Contains(sliderName))
                    {
                        slider = tempSlider;
                        break;
                    }
                }
            }
        }

        return slider;
    }

    //Checks if an object is in the players view
    public static bool IsInCameraView(Camera cam, Renderer targetRenderer)
    {
        if (targetRenderer == null) return false;

        // Calculate the 6 planes that form the camera's viewing frustum
        Plane[] planes = GeometryUtility.CalculateFrustumPlanes(cam);

        // Test if the renderer's bounding box is inside those planes
        return GeometryUtility.TestPlanesAABB(planes, targetRenderer.bounds);
    }

    //This fades in the black bars
    public static IEnumerator FadeInCanvasGroup(CanvasGroup canvasGroup, float duration)
    {
        if (canvasGroup != null)
        {
            if (canvasGroup.alpha < 1)
            {
                //This sets the starting alpha value to 0
                float alpha1 = canvasGroup.alpha;

                //This fades in the canvas
                while (alpha1 < 1)
                {
                    alpha1 = alpha1 + (1f / (60f * duration));

                    if (canvasGroup != null)
                    {
                        canvasGroup.alpha = alpha1;
                    }

                    yield return new WaitForSecondsRealtime(0.016f);
                }
            }
        }
    }

    //This fades out the black bars
    public static IEnumerator FadeOutCanvasGroup(CanvasGroup canvasGroup, float duration)
    {
        if (canvasGroup != null)
        {
            if (canvasGroup.alpha > 0)
            {
                //This sets the starting alpha value to 1
                float alpha = canvasGroup.alpha;

                //This fades the canvas out
                while (alpha > 0)
                {
                    alpha = alpha - (1f / (60f * duration));

                    if (canvasGroup != null)
                    {
                        canvasGroup.alpha = alpha;
                    }

                    yield return new WaitForSecondsRealtime(0.016f);
                }
            }
        }
    }

    //This fades out the a canvas group
    public static IEnumerator FadeInAndOutCanvasGroup(CanvasGroup canvasGroup, float duration, float minAlpha = 0)
    {
        if (canvasGroup != null)
        {
            //This sets the starting alpha value to 0
            float alpha = canvasGroup.alpha;

            //This fades in the canvas
            while (alpha < 1)
            {
                alpha = alpha + (1f / (60f * 0.5f));

                if (canvasGroup != null)
                {
                    canvasGroup.alpha = alpha;
                }

                yield return new WaitForSecondsRealtime(0.016f);
            }

            //This sets the starting alpha value to 1
            alpha = canvasGroup.alpha;

            yield return new WaitForSecondsRealtime(duration - 1f);

            //This fades the canvas out
            while (alpha > minAlpha)
            {
                alpha = alpha - (1f / (60f * (0.5f)));

                if (canvasGroup != null)
                {
                    canvasGroup.alpha = alpha;
                }

                yield return new WaitForSecondsRealtime(0.016f);
            }
        }
    }

    //This fades out the a canvas group
    public static IEnumerator FlashCanvasGroup(CanvasGroup canvasGroup, float duration)
    {
        if (canvasGroup != null)
        {
            //This sets the starting alpha value to 0
            float alpha = canvasGroup.alpha;

            //This fades in the canvas
            while (alpha < 1)
            {
                alpha = alpha + (1f / (60f * duration));

                if (canvasGroup != null)
                {
                    canvasGroup.alpha = alpha;
                }

                yield return new WaitForSecondsRealtime(0.016f);
            }

            //This sets the starting alpha value to 1
            alpha = canvasGroup.alpha;

            //This fades the canvas out
            while (alpha > 0)
            {
                alpha = alpha - (1f / (60f * (duration / 2f)));

                if (canvasGroup != null)
                {
                    canvasGroup.alpha = alpha;
                }

                yield return new WaitForSecondsRealtime(0.016f);
            }
        }
    }

    #endregion
}
