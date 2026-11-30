using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

// A ground vehicle that can be boarded from foot mode. Instances are created
// by PlanetNavigation when a prop is flagged as pilotable in the JSON data.
// The blue ring is the same terrain-hugging halo used by ship boarding, so the
// visual and the boarding test always agree on the radius.
public class PilotableVehicle : MonoBehaviour
{
    private static readonly List<PilotableVehicle> vehicles = new List<PilotableVehicle>();

    [Header("Identity")]
    public string displayName = "Speeder X-34";

    [Header("Boarding")]
    [Tooltip("Radius (metres) of the blue ring around the vehicle.")]
    public float boardRadius = 5f;
    public Color boardRingColor = new Color(0.24f, 0.62f, 1f, 1f);

    [Header("Movement")]
    [Tooltip("Height above the terrain while the speeder hovers.")]
    public float hoverHeight = 1.1f;
    public float maxSpeed = 32f;
    public float reverseSpeed = 10f;
    public float acceleration = 22f;
    public float brakeStrength = 40f;
    public float turnSpeed = 100f;
    public float boostMultiplier = 1.6f;

    public bool Occupied { get; private set; }
    public float CurrentSpeed { get; private set; }

    private LandingZone boardingZone;
    private float heading;

    public static PilotableVehicle FindNearest(Vector3 worldPosition)
    {
        PilotableVehicle best = null;
        float bestDistance = float.MaxValue;

        foreach (PilotableVehicle vehicle in vehicles)
        {
            if (vehicle == null || vehicle.Occupied == true)
                continue;

            if (vehicle.Contains(worldPosition) == false)
                continue;

            float distance = (vehicle.transform.position - worldPosition).sqrMagnitude;

            if (distance < bestDistance)
            {
                bestDistance = distance;
                best = vehicle;
            }
        }

        return best;
    }

    public bool Contains(Vector3 worldPosition)
    {
        Vector3 delta = worldPosition - transform.position;
        delta.y = 0f;
        return delta.sqrMagnitude <= boardRadius * boardRadius;
    }

    private void Awake()
    {
        heading = transform.eulerAngles.y;
    }

    private void Start()
    {
        if (vehicles.Contains(this) == false)
            vehicles.Add(this);

        CreateBoardingZone();
        RefreshBoardingZone();
    }

    private void OnDestroy()
    {
        vehicles.Remove(this);

        if (boardingZone != null)
        {
            Destroy(boardingZone.gameObject);
            boardingZone = null;
        }
    }

    private void Update()
    {
        // Only an empty vehicle invites the player to climb aboard.
        if (Occupied == false)
            RefreshBoardingZone();
    }

    private void CreateBoardingZone()
    {
        GameObject zoneGO = new GameObject("VehicleBoardingZone_" + displayName);
        Scene scene = SceneFunctions.GetScene();

        if (scene != null)
            zoneGO.transform.SetParent(scene.transform, false);

        boardingZone = zoneGO.AddComponent<LandingZone>();
        boardingZone.radius = Mathf.Max(1f, boardRadius);
        boardingZone.color = boardRingColor;
    }

    private void RefreshBoardingZone()
    {
        if (boardingZone == null || Occupied == true)
            return;

        float ground = SampleGroundHeight(transform.position);

        if (float.IsNaN(ground) == true)
        {
            boardingZone.Hide();
            return;
        }

        boardingZone.radius = Mathf.Max(1f, boardRadius);
        boardingZone.Show(new Vector3(transform.position.x, ground, transform.position.z), ground);
    }

    // Called by GroundCharacterController when the player boards / leaves.
    public void SetOccupied(bool occupied)
    {
        Occupied = occupied;

        if (Occupied == true)
        {
            heading = transform.eulerAngles.y;
            CurrentSpeed = 0f;

            if (boardingZone != null)
                boardingZone.Hide();

            return;
        }

        CurrentSpeed = 0f;
        RefreshBoardingZone();
    }

    // Returns the right-seat anchor authored in the prefab. The fallback keeps
    // older prefabs usable if the anchor has not been added yet.
    public Transform GetDriverSeat()
    {
        Transform seat = transform.Find("DriverSeatRight");

        if (seat == null)
        {
            GameObject fallback = new GameObject("DriverSeatRight_Fallback");
            fallback.transform.SetParent(transform, false);
            fallback.transform.localPosition = new Vector3(0.2f, -0.25f, -0.25f);
            fallback.transform.localRotation = Quaternion.identity;
            fallback.transform.localScale = Vector3.one;
            seat = fallback.transform;
        }

        return seat;
    }

    // Places the character beside the door, on the terrain, when dismounting.
    public Vector3 GetDismountPosition()
    {
        Vector3 position = transform.position + transform.right * (boardRadius * 0.55f);
        float ground = SampleGroundHeight(position);

        if (float.IsNaN(ground) == false)
            position.y = ground;

        return position;
    }

    // Drives the vehicle from foot-mode input. No Rigidbody is required: the
    // speeder follows the terrain and stays level, like a hovering speeder.
    public void Drive(Keyboard keyboard, Gamepad gamepad, float deltaTime)
    {
        if (deltaTime <= 0f)
            return;

        float throttle = 0f;
        float steer = 0f;
        bool braking = false;
        bool boosting = false;

        if (keyboard != null)
        {
            if (keyboard.wKey.isPressed == true || keyboard.upArrowKey.isPressed == true) throttle += 1f;
            if (keyboard.sKey.isPressed == true || keyboard.downArrowKey.isPressed == true) throttle -= 1f;
            if (keyboard.aKey.isPressed == true || keyboard.leftArrowKey.isPressed == true) steer -= 1f;
            if (keyboard.dKey.isPressed == true || keyboard.rightArrowKey.isPressed == true) steer += 1f;

            braking = keyboard.spaceKey.isPressed == true;
            boosting = keyboard.leftShiftKey.isPressed == true || keyboard.rightShiftKey.isPressed == true;
        }

        if (gamepad != null)
        {
            throttle += gamepad.rightTrigger.ReadValue() - gamepad.leftTrigger.ReadValue();
            steer += gamepad.leftStick.ReadValue().x;
            braking = braking || gamepad.buttonSouth.isPressed == true;
            boosting = boosting || gamepad.rightShoulder.isPressed == true;
        }

        throttle = Mathf.Clamp(throttle, -1f, 1f);
        steer = Mathf.Clamp(steer, -1f, 1f);

        float speedLimit = maxSpeed * (boosting == true ? boostMultiplier : 1f);

        if (braking == true)
        {
            CurrentSpeed = Mathf.MoveTowards(CurrentSpeed, 0f, brakeStrength * deltaTime);
        }
        else if (Mathf.Abs(throttle) > 0.01f)
        {
            CurrentSpeed += throttle * acceleration * deltaTime;
        }
        else
        {
            CurrentSpeed = Mathf.MoveTowards(CurrentSpeed, 0f, acceleration * 0.6f * deltaTime);
        }

        CurrentSpeed = Mathf.Clamp(CurrentSpeed, -reverseSpeed, speedLimit);

        float steeringAuthority = Mathf.Clamp01(0.25f + Mathf.Abs(CurrentSpeed) / Mathf.Max(maxSpeed, 1f));
        heading += steer * turnSpeed * steeringAuthority * deltaTime;

        Vector3 position = transform.position + transform.forward * (CurrentSpeed * deltaTime);
        float ground = SampleGroundHeight(position);

        if (float.IsNaN(ground) == false)
            position.y = ground + hoverHeight;

        transform.rotation = Quaternion.Euler(0f, heading, 0f);
        transform.position = position;
    }

    private static float SampleGroundHeight(Vector3 worldPosition)
    {
        Vector3 origin = new Vector3(worldPosition.x, worldPosition.y + 400f, worldPosition.z);
        RaycastHit[] hits = Physics.RaycastAll(origin, Vector3.down, origin.y + 2000f, ~0, QueryTriggerInteraction.Ignore);
        float best = float.NegativeInfinity;

        foreach (RaycastHit hit in hits)
        {
            if (hit.transform == null || hit.transform.name.StartsWith("Tile_") == false)
                continue;

            if (hit.point.y > best)
                best = hit.point.y;
        }

        return float.IsNegativeInfinity(best) ? float.NaN : best;
    }
}
