using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

// Combate a distancia a pie (sandbox): F desenfunda/envaina la DH-17 (Y en
// mando), click izquierdo / RT dispara, R recarga (X en mando).
// - Secuencia: DrawingGun -> arma instanciada en la mano -> reticula
//   centrada como las naves -> Shooting por disparo -> lasers.
// - Reticula: reutiliza el Crosshair de las naves, fijo al centro (la camara
//   apunta, no el raton). GroundCompass lo oculta al bajar; aqui se
//   re-muquea solo con el arma fuera.
// - Impactos: reutiliza VehicleLaserImpact (splash + mancha negra + chispas
//   + polvo/humo + audio), con retardo distancia/velocidad como los walkers.
// - Municion completa: cargador + reserva por arma (ver WeaponTypes.json).
public class FootWeaponCombat : MonoBehaviour
{
    public static FootWeaponCombat Instance { get; private set; }

    [Header("Catalog")]
    [Tooltip("JSON en Resources/files/ con el catalogo de armas de mano.")]
    public string weaponCatalogResource = "files/WeaponTypes";
    [Tooltip("Arma inicial si no hay save. Debe existir en WeaponTypes.json.")]
    public string defaultWeaponId = "dh17_blaster";
    [Tooltip("Prefab fallback path: Resources/objects/weapons/<prefab>.")]
    public string weaponPrefabFolder = "objects/weapons/";

    [Header("Aim")]
    [Tooltip("Distancia maxima del rayo de apuntado centrado.")]
    public float aimDistance = 300f;

    private class AmmoState
    {
        public int magazine;
        public int reserve;
    }

    private readonly Dictionary<string, FootWeaponType> catalog =
        new Dictionary<string, FootWeaponType>(System.StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, AmmoState> ammo =
        new Dictionary<string, AmmoState>(System.StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> unlocked =
        new HashSet<string>(System.StringComparer.OrdinalIgnoreCase);

    private string equippedId;
    private bool armed;
    private bool drawing;
    private bool reloading;
    private float nextFireTime;
    private GameObject weaponInstance;
    private Transform muzzle;

    private ParticleSystem bolts;
    private ParticleSystemRenderer boltRenderer;
    private readonly List<Vector4> boltData = new List<Vector4>(1);
    private GameObject redLight;
    private GameObject greenLight;
    private GameObject yellowLight;

    // Trazadora boca->impacto + fogonazo: a corta distancia el rayo (lento
    // pero aun rapido por fotograma) ya esta en el blanco en su primer
    // frame visible, asi que sin esto nunca se ve salir del arma.
    private LineRenderer tracer;
    private Light muzzleFlash;
    private Coroutine tracerRoutine;

    public string EquippedWeaponId { get { return string.IsNullOrEmpty(equippedId) ? defaultWeaponId : equippedId; } }
    public bool IsArmed { get { return armed; } }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Bootstrap()
    {
        if (Instance != null)
            return;
        new GameObject("FootWeaponCombat").AddComponent<FootWeaponCombat>();
    }

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;
        DontDestroyOnLoad(gameObject);
        LoadCatalog();
    }

    private void OnDestroy()
    {
        if (Instance == this)
            Instance = null;
    }

    private void LoadCatalog()
    {
        catalog.Clear();

        TextAsset file = Resources.Load(weaponCatalogResource) as TextAsset;
        if (file == null)
        {
            Debug.LogWarning("[FootWeapon] Falta Resources/" + weaponCatalogResource + ".json");
            return;
        }

        FootWeaponTypes types = JsonUtility.FromJson<FootWeaponTypes>(file.text);
        if (types == null || types.weaponTypesData == null)
            return;

        foreach (FootWeaponType def in types.weaponTypesData)
        {
            if (def == null || string.IsNullOrEmpty(def.type))
                continue;
            catalog[def.type] = def;

            if (ammo.ContainsKey(def.type) == false)
            {
                ammo[def.type] = new AmmoState
                {
                    magazine = def.magazineSize,
                    reserve = def.infiniteReserve ? int.MaxValue : def.startReserve
                };
            }
        }

        if (string.IsNullOrEmpty(equippedId) && catalog.ContainsKey(defaultWeaponId))
        {
            equippedId = defaultWeaponId;
            unlocked.Add(defaultWeaponId);
        }
    }

    private FootWeaponType Equipped
    {
        get
        {
            FootWeaponType def;
            if (catalog.TryGetValue(EquippedWeaponId, out def))
                return def;
            return null;
        }
    }

    private void Update()
    {
        // Guardado rapido sandbox (F5) en modo galaxia, a pie o en nave.
        try
        {
            Keyboard kb = Keyboard.current;
            if (kb != null && kb.f5Key.wasPressedThisFrame)
            {
                Scene sceneNow = SceneFunctions.GetScene();
                if (sceneNow != null && sceneNow.mainShip != null)
                {
                    if (GalaxySaveManager.Save())
                        Log("Partida sandbox guardada.");
                    else
                        Log("Could not store the sandbox save.");
                }
            }
        }
        catch (System.Exception) { }

        if (GalaxyModeScreen.IsWorldOverlayOpen)
            return;

        GroundCharacterController walker = GroundCharacterController.Instance;
        bool onFoot = walker != null && walker.IsActive
            && walker.CharacterObject != null && walker.CharacterAnimator != null;

        if (onFoot == false)
        {
            if (armed || weaponInstance != null)
                CleanupSilent();
            return;
        }

        // No armas dentro de vehiculos: el Animator lleva Driving = true.
        bool driving = false;
        try { driving = walker.CharacterAnimator.GetBool("Driving"); }
        catch (System.Exception) { driving = false; }

        if (driving)
        {
            // Al subir al vehiculo se envaina en seco (sin reverso): la pose
            // Driving de cuerpo completo toma el control via AnyState.
            if (armed)
                ToggleDraw(walker, true);
            return;
        }

        HandleInput(walker);
    }

    // La reticula SOLO se gestiona a pie. Fuera de a pie (nave, menus) el
    // HUD de la nave es el dueño: no tocarla o la apagariamos cada frame
    // despues de que Hud.DisplayCrosshair la encienda. Al volante de un
    // vehiculo la gestiona PilotableWalkerVehicle: tampoco tocarla.
    private void LateUpdate()
    {
        GroundCharacterController walker = GroundCharacterController.Instance;
        bool onFoot = walker != null && walker.IsActive
            && walker.CharacterObject != null && walker.CharacterAnimator != null;

        if (onFoot == false)
            return;

        bool driving = false;

        if (onFoot)
        {
            try { driving = walker.CharacterAnimator.GetBool("Driving"); }
            catch (System.Exception) { driving = false; }
        }

        if (driving)
            return;

        UpdateCrosshair(armed, Equipped);
    }

    private void HandleInput(GroundCharacterController walker)
    {
        Keyboard keyboard = Keyboard.current;
        Gamepad pad = Gamepad.current;

        bool toggle = (keyboard != null && keyboard.fKey.wasPressedThisFrame)
            || (pad != null && pad.buttonNorth.wasPressedThisFrame);
        bool reloadKey = (keyboard != null && keyboard.rKey.wasPressedThisFrame)
            || (pad != null && pad.buttonWest.wasPressedThisFrame);
        bool trigger = (Mouse.current != null && Mouse.current.leftButton.isPressed)
            || (pad != null && pad.rightTrigger.isPressed);

        if (toggle)
            ToggleDraw(walker);

        // M03: weapon switching works holstered too (draw shows the new one).
        // Wheel cycles, digits select directly, gamepad D-pad left/right cycles.
        try
        {
            float wheel = Mouse.current != null ? Mouse.current.scroll.ReadValue().y : 0f;
            if (Mathf.Abs(wheel) > 0.01f)
                CycleWeapon(wheel > 0f ? 1 : -1);

            if (keyboard != null)
            {
                if (keyboard.digit1Key.wasPressedThisFrame) SelectWeaponByIndex(0);
                if (keyboard.digit2Key.wasPressedThisFrame) SelectWeaponByIndex(1);
                if (keyboard.digit3Key.wasPressedThisFrame) SelectWeaponByIndex(2);
                if (keyboard.digit4Key.wasPressedThisFrame) SelectWeaponByIndex(3);
                if (keyboard.digit5Key.wasPressedThisFrame) SelectWeaponByIndex(4);
            }

            if (pad != null)
            {
                if (pad.dpad.left.wasPressedThisFrame) CycleWeapon(-1);
                if (pad.dpad.right.wasPressedThisFrame) CycleWeapon(1);
            }
        }
        catch (System.Exception) { }

        // M03b: fists (holstered only; V / gamepad East).
        try { PlayerMelee.HandleInput(walker); }
        catch (System.Exception) { }

        if (armed == false || drawing || reloading)
            return;

        if (reloadKey)
        {
            StartCoroutine(ReloadRoutine());
            return;
        }

        if (trigger == false)
            return;

        Fire(walker);
    }

    // M03: public weapon switching. Deterministic alphabetical order over
    // the unlocked set so the wheel never surprises. Hole-safe: unknown or
    // locked ids are rejected, never equipped.
    public bool EquipWeapon(string weaponId)
    {
        if (string.IsNullOrEmpty(weaponId) || drawing || reloading)
            return false;

        string key = weaponId.Trim().ToLowerInvariant();

        if (catalog.ContainsKey(key) == false)
            return false;

        bool owned = false;
        foreach (string id in unlocked)
        {
            if (id != null && id.Trim().ToLowerInvariant() == key)
            {
                owned = true;
                break;
            }
        }

        if (owned == false)
            return false;

        if (equippedId != null && equippedId.Trim().ToLowerInvariant() == key)
            return true;

        ImportAmmo(key, ExportAmmo(), ExportUnlocked());
        return true;
    }

    public void CycleWeapon(int direction)
    {
        try
        {
            List<string> order = new List<string>(unlocked);
            order.Sort(System.StringComparer.Ordinal);

            if (order.Count < 2)
                return;

            string current = equippedId != null ? equippedId.Trim().ToLowerInvariant() : "";
            int index = 0;
            for (int i = 0; i < order.Count; i++)
            {
                if (order[i] != null && order[i].Trim().ToLowerInvariant() == current)
                {
                    index = i;
                    break;
                }
            }

            index = (index + (direction >= 0 ? 1 : -1) + order.Count) % order.Count;
            EquipWeapon(order[index]);
        }
        catch (System.Exception) { }
    }

    public void SelectWeaponByIndex(int index)
    {
        try
        {
            List<string> order = new List<string>(unlocked);
            order.Sort(System.StringComparer.Ordinal);

            if (index >= 0 && index < order.Count)
                EquipWeapon(order[index]);
        }
        catch (System.Exception) { }
    }

    private void ToggleDraw(GroundCharacterController walker, bool instant = false)
    {
        if (drawing || reloading)
            return;

        FootWeaponType def = Equipped;
        Animator animator = walker != null ? walker.CharacterAnimator : null;

        if (armed == false)
        {
            if (def == null)
            {
                Log("No weapon equipped.");
                return;
            }

            armed = true;
            drawing = true;

            if (animator != null)
            {
                try { animator.SetBool("WeaponDrawn", true); } catch (System.Exception) { }
                if (HasState(animator, def.drawClip))
                {
                    // Via AnyState + trigger Draw: se reproduce una vez y no
                    // re-entra al volver a Idle (con el bool solo entraria en
                    // bucle). Sin trigger en el controller: CrossFade directo.
                    bool hasTrigger = false;
                    try
                    {
                        foreach (AnimatorControllerParameter p in animator.parameters)
                        {
                            if (p.name == "Draw" && p.type == AnimatorControllerParameterType.Trigger)
                            {
                                hasTrigger = true;
                                break;
                            }
                        }
                    }
                    catch (System.Exception) { }
                    try
                    {
                        if (hasTrigger == true)
                            animator.SetTrigger("Draw");
                        else
                            animator.CrossFadeInFixedTime(def.drawClip, 0.12f);
                    }
                    catch (System.Exception) { }
                }
            }

            PlayClip(walker, def.drawAudio, 0.5f);
            StartCoroutine(DrawRoutine(walker, def));
        }
        else
        {
            armed = false;
            SetAimWeight(animator, 0f);

            if (animator != null)
            {
                try { animator.SetBool("WeaponDrawn", false); } catch (System.Exception) { }
                try { animator.ResetTrigger("Draw"); } catch (System.Exception) { }
                try { animator.ResetTrigger("Holster"); } catch (System.Exception) { }
            }

            if (weaponInstance != null)
                Destroy(weaponInstance);
            weaponInstance = null;
            muzzle = null;

            // Enfunde inverso: el estado Holster (velocidad -1) NO retrocede
            // al entrar con Play (el tiempo normalizado sube y la pose queda
            // congelada en el final), asi que se barre el estado de desenfunde
            // hacia atras a mano (ver HolsterRoutine). Instantaneo (al subir
            // al vehiculo): sin reverso, Driving toma la base directamente.
            if (instant == false && animator != null && walker != null && HasState(animator, def.drawClip))
            {
                StartCoroutine(HolsterRoutine(animator, def));
            }
            else if (animator != null && HasState(animator, "Idle"))
            {
                try { animator.CrossFadeInFixedTime("Idle", 0.15f); } catch (System.Exception) { }
            }
        }
    }

    // Capa "Aim" (override torso-brazos): 1 = pose de apuntado, 0 = base
    // libre. Fundido rapido para no pegar tiron de brazos.
    private Coroutine aimWeightRoutine;

    private static int AimLayer(Animator animator)
    {
        if (animator == null)
            return -1;
        try { return animator.GetLayerIndex("Aim"); }
        catch (System.Exception) { return -1; }
    }

    private void SetAimWeight(Animator animator, float target)
    {
        int layer = AimLayer(animator);
        if (layer < 0)
            return;

        if (aimWeightRoutine != null)
        {
            try { StopCoroutine(aimWeightRoutine); } catch (System.Exception) { }
            aimWeightRoutine = null;
        }

        if (Mathf.Approximately(target, 1f) == false && Mathf.Approximately(target, 0f) == false)
            target = target >= 0.5f ? 1f : 0f;

        aimWeightRoutine = StartCoroutine(AimWeightRoutine(animator, layer, target));
    }

    private IEnumerator AimWeightRoutine(Animator animator, int layer, float target)
    {
        float start = 0f;
        try { start = animator.GetLayerWeight(layer); }
        catch (System.Exception) { yield break; }

        if (Mathf.Approximately(start, target))
        {
            aimWeightRoutine = null;
            yield break;
        }

        float t = 0f;
        while (t < 1f)
        {
            if (animator == null)
                break;
            t += Time.deltaTime / 0.25f;
            try { animator.SetLayerWeight(layer, Mathf.Lerp(start, target, Mathf.Min(1f, t))); }
            catch (System.Exception) { break; }
            yield return null;
        }

        aimWeightRoutine = null;
    }

    // Enfunde: reproduce el estado de desenfunde al reves barriendo el tiempo
    // normalizado de 1 a 0 con el Animator pausado (speed 0 + Play/Update por
    // frame), y al terminar vuelve a Idle. Si el jugador desenfunda a mitad
    // (armed == true), restaura la velocidad y Draw toma el control.
    private IEnumerator HolsterRoutine(Animator animator, FootWeaponType def)
    {
        if (animator == null || def == null)
            yield break;

        float prevSpeed = animator.speed;
        float duration = def.drawTime > 0f ? def.drawTime : 0.45f;

        try
        {
            animator.speed = 0f;
            animator.Play(def.drawClip, 0, 0.999f);
            animator.Update(0.001f);

            AnimatorClipInfo[] clips = animator.GetCurrentAnimatorClipInfo(0);
            if (clips != null && clips.Length > 0 && clips[0].clip != null)
                duration = Mathf.Max(0.1f, clips[0].clip.length);
        }
        catch (System.Exception)
        {
            try { animator.speed = prevSpeed; } catch (System.Exception) { }
            yield break;
        }

        float t = 0.999f;

        while (t > 0f && armed == false && animator != null)
        {
            t -= Time.deltaTime / duration;

            try
            {
                animator.Play(def.drawClip, 0, Mathf.Clamp01(t));
                animator.Update(0.001f);
            }
            catch (System.Exception) { break; }

            yield return null;
        }

        try { animator.speed = prevSpeed; } catch (System.Exception) { }

        GroundCharacterController walkerAfter = GroundCharacterController.Instance;
        Animator animatorAfter = walkerAfter != null ? walkerAfter.CharacterAnimator : null;

        if (armed == false && animatorAfter != null
            && walkerAfter.CharacterObject != null && HasState(animatorAfter, "Idle"))
        {
            try { animatorAfter.CrossFadeInFixedTime("Idle", 0.15f); } catch (System.Exception) { }
        }
    }

    private IEnumerator DrawRoutine(GroundCharacterController walker, FootWeaponType def)
    {
        float wait = def != null && def.drawTime > 0f ? def.drawTime : 0.45f;
        yield return new WaitForSeconds(wait);
        drawing = false;

        if (armed && walker != null && walker.CharacterObject != null)
            AttachWeapon(walker, def);

        // La pose de apuntado (capa Aim) entra al terminar el desenfunde,
        // no durante: si no, pisaria los brazos del propio DrawingGun.
        Animator animator = walker != null ? walker.CharacterAnimator : null;
        if (armed && animator != null && AimLayer(animator) >= 0 && def != null)
        {
            yield return new WaitUntil(() =>
            {
                try { return animator == null || animator.GetCurrentAnimatorStateInfo(0).IsName(def.drawClip) == false; }
                catch (System.Exception) { return true; }
            });

            if (armed)
                SetAimWeight(animator, 1f);
        }
    }

    private IEnumerator ReloadRoutine()
    {
        FootWeaponType def = Equipped;
        if (def == null)
            yield break;

        AmmoState state = GetAmmo(def.type);
        if (state.magazine >= def.magazineSize || (state.reserve <= 0 && def.infiniteReserve == false))
            yield break;

        reloading = true;
        PlayClipOnFoot(def.reloadAudio, 0.6f);
        yield return new WaitForSeconds(Mathf.Max(0.2f, def.reloadTime));

        if (def.infiniteReserve)
        {
            state.magazine = def.magazineSize;
        }
        else
        {
            int need = def.magazineSize - state.magazine;
            int take = Mathf.Min(need, state.reserve);
            state.magazine += take;
            state.reserve -= take;
        }

        reloading = false;
    }

    private void Fire(GroundCharacterController walker)
    {
        FootWeaponType def = Equipped;
        if (def == null || Time.time < nextFireTime)
            return;

        AmmoState state = GetAmmo(def.type);

        if (state.magazine <= 0)
        {
            nextFireTime = Time.time + 0.3f;
            PlayClipOnFoot(def.dryAudio, 0.5f);
            StartCoroutine(ReloadRoutine());
            return;
        }

        nextFireTime = Time.time + Mathf.Max(0.05f, def.fireInterval);
        EnsureBoltSystem(def);
        if (bolts == null)
            return;

        Vector3 aimPoint;
        Vector3 aimNormal;
        Collider aimCollider;
        GetCenterAim(walker, def.range > 0f ? def.range : aimDistance,
            out aimPoint, out aimNormal, out aimCollider);

        // M03: enemy hits. The center ray already returns any collider, so a
        // hostile is one parent lookup away (no bolt-pipeline changes).
        if (aimCollider != null)
        {
            try
            {
                FootEnemy enemy = aimCollider.GetComponentInParent<FootEnemy>();
                if (enemy != null && enemy.dead == false)
                    enemy.TakeDamage(CombatCalc.EnemyDamageAfterArmor(def.damage, enemy.Armor), aimPoint,
                        false, def.damage >= 20f);
            }
            catch (System.Exception) { }
        }

        Vector3 from = muzzle != null ? muzzle.position : MuzzleFallback(walker);
        Vector3 dir = aimPoint - from;
        if (dir.sqrMagnitude < 0.01f)
            dir = walker.CharacterObject.transform.forward;
        dir.Normalize();

        // El personaje encara a donde mira la camara al disparar (tercera
        // persona con reticula centrada).
        try
        {
            float yaw = walker.ViewYaw;
            walker.CharacterObject.transform.rotation = Quaternion.RotateTowards(
                walker.CharacterObject.transform.rotation,
                Quaternion.Euler(0f, yaw, 0f),
                540f * Time.deltaTime);
        }
        catch (System.Exception) { }

        ApplyBoltLook(def.boltColor);
        bolts.transform.position = from;
        bolts.transform.rotation = Quaternion.LookRotation(dir, Vector3.up);
        bolts.Emit(1);

        int alive = bolts.particleCount;
        if (alive > 0)
        {
            boltData.Clear();
            Vector4 payload = new Vector4(1f, 100f, BoltColorToInt(def.boltColor), 0f);
            for (int i = 0; i < alive; i++)
                boltData.Add(payload);
            bolts.SetCustomParticleData(boltData, ParticleSystemCustomData.Custom1);
        }

        float dist = Vector3.Distance(from, aimPoint);
        float boltSpeed = def.boltSpeed > 0f ? def.boltSpeed : 60f;
        VehicleLaserImpact.Schedule(aimPoint, aimNormal, aimCollider,
            dist / boltSpeed, BoltTint(def.boltColor));

        // Trazadora + fogonazo: el origen del disparo se ve siempre, tambien
        // a quemarropa donde el rayo ya nace en el objetivo.
        ShowTracerFx(from, aimPoint, def);

        PlayClip(walker, def.fireAudio, 0.7f);
        state.magazine--;

        Animator animator = walker.CharacterAnimator;
        // Capa Aim: reproduce el disparo (ShootFire) y vuelve sola a AimHold;
        // la base (piernas) no se toca, asi se puede disparar andando.
        // Sin capa Aim (controller antiguo): fallback al crossfade de base.
        int aimLayer = AimLayer(animator);
        if (animator != null && aimLayer >= 0 && HasStateOnLayer(animator, aimLayer, "ShootFire"))
        {
            try { animator.CrossFadeInFixedTime("ShootFire", 0.08f, aimLayer); } catch (System.Exception) { }
        }
        else if (animator != null && HasState(animator, def.shootClip) && animator.GetCurrentAnimatorStateInfo(0).IsName(def.shootClip) == false)
        {
            try { animator.CrossFadeInFixedTime(def.shootClip, 0.05f); } catch (System.Exception) { }
        }
    }

    // Estados de una capa concreta (la base es la 0). Sin esto, HasState solo
    // mira la base y el fallback se confundiria con la capa Aim.
    private static bool HasStateOnLayer(Animator animator, int layer, string stateName)
    {
        if (animator == null || layer < 0 || string.IsNullOrEmpty(stateName))
            return false;
        try { return animator.HasState(layer, Animator.StringToHash(stateName)); }
        catch (System.Exception) { return false; }
    }

    // Rayo centrada-pantalla (como naves): la camara manda, el personaje sigue.
    private void GetCenterAim(GroundCharacterController walker, float range,
        out Vector3 point, out Vector3 normal, out Collider collider)
    {
        // The menu and the arena can both have a MainCamera-tagged camera.
        // Prefer the camera currently borrowed/following the player on foot.
        Camera camera = null;
        try
        {
            if (walker != null)
                camera = walker.ViewCamera;
        }
        catch (System.Exception) { }

        if (camera == null)
            camera = Camera.main;

        if (camera == null)
        {
            OGCamera og = OGCameraFunctions.GetOGCamera();
            if (og != null && og.mainCamera != null)
                camera = og.mainCamera.GetComponent<Camera>();
        }

        if (camera == null)
        {
            point = walker.CharacterObject.transform.position
                + walker.CharacterObject.transform.forward * range;
            normal = Vector3.up;
            collider = null;
            return;
        }

        Ray ray = camera.ScreenPointToRay(new Vector3(Screen.width * 0.5f, Screen.height * 0.5f, 0f));
        RaycastHit[] hits = Physics.RaycastAll(ray, range, ~0, QueryTriggerInteraction.Ignore);
        float best = float.PositiveInfinity;
        RaycastHit hit = new RaycastHit();
        bool found = false;

        foreach (RaycastHit h in hits)
        {
            if (h.collider == null || h.transform == null)
                continue;
            if (walker.CharacterObject != null
                && (h.transform == walker.CharacterObject.transform
                    || h.transform.IsChildOf(walker.CharacterObject.transform)))
                continue;
            if (weaponInstance != null
                && (h.transform == weaponInstance.transform
                    || h.transform.IsChildOf(weaponInstance.transform)))
                continue;
            if (h.distance < best)
            {
                best = h.distance;
                hit = h;
                found = true;
            }
        }

        if (found)
        {
            point = hit.point;
            normal = hit.normal;
            collider = hit.collider;
            return;
        }

        point = ray.origin + ray.direction * range;
        normal = Vector3.up;
        collider = null;
    }

    private void AttachWeapon(GroundCharacterController walker, FootWeaponType def)
    {
        if (weaponInstance != null)
            Destroy(weaponInstance);

        Transform hand = FindDeepChild(walker.CharacterObject.transform, def.handAnchor);
        if (hand == null)
            hand = FindDeepChild(walker.CharacterObject.transform, "RightHand");

        GameObject prefab = Resources.Load<GameObject>(weaponPrefabFolder + def.prefab);
        if (prefab != null && hand != null)
        {
            // Se respeta el local transform del prefab: ahi va la
            // orientacion en mano (la DH-17 lleva yaw -90 para cañon al
            // frente) y la posicion de agarre. No resetear a identidad.
            weaponInstance = Instantiate(prefab, hand, false);
            weaponInstance.name = def.prefab;
        }
        else
        {
            // Placeholder hasta crear el prefab con el MCP (ver WEAPONS.md):
            // no bloquea el disparo ni el save.
            GameObject box = GameObject.CreatePrimitive(PrimitiveType.Cube);
            box.name = def.prefab + "_placeholder";
            Collider c = box.GetComponent<Collider>();
            if (c != null)
                Destroy(c);
            box.transform.localScale = new Vector3(0.06f, 0.12f, 0.35f);
            if (hand != null)
            {
                box.transform.SetParent(hand, false);
                box.transform.localPosition = new Vector3(0f, -0.02f, 0.08f);
                box.transform.localRotation = Quaternion.identity;
            }
            else if (walker.CharacterObject != null)
            {
                box.transform.SetParent(walker.CharacterObject.transform, false);
                box.transform.localPosition = new Vector3(0.25f, 1.1f, 0.3f);
            }
            weaponInstance = box;

            Debug.LogWarning("[FootWeapon] Falta el prefab Resources/" + weaponPrefabFolder
                + def.prefab + " (crealo con manage_asset desde el FBX). Uso placeholder.");
        }

        muzzle = null;
        if (weaponInstance != null && string.IsNullOrEmpty(def.muzzleName) == false)
            muzzle = FindDeepChild(weaponInstance.transform, def.muzzleName);
    }

    private Vector3 MuzzleFallback(GroundCharacterController walker)
    {
        // Right-hand side so the bolt starts next to the body (visible from
        // the over-shoulder camera) instead of inside the torso.
        Transform t = walker.CharacterObject.transform;
        return t.position
            + Vector3.up * 1.3f
            + t.right * 0.35f
            + t.forward * 0.6f;
    }

    private void UpdateCrosshair(bool visible, FootWeaponType def)
    {
        Hud hud = GameObject.FindAnyObjectByType<Hud>();
        if (hud == null)
            return;

        if (hud.crosshair == null)
            hud.crosshair = HudFunctions.FindCanvasGroupExact(hud, "Crosshair");
        if (hud.crosshair == null)
            return;

        GameObject go = hud.crosshair.gameObject;

        if (visible == false)
        {
            if (hud.crosshair.alpha != 0f)
                hud.crosshair.alpha = 0f;
            return;
        }

        if (go.activeSelf == false)
            go.SetActive(true);
        hud.crosshair.alpha = 1f;

        if (hud.crosshairImage == null)
            hud.crosshairImage = hud.crosshair.GetComponent<UnityEngine.UI.Image>();
        if (hud.crosshairImage != null)
            hud.crosshairImage.color = BoltTint(def != null ? def.boltColor : "red");

        if (go.transform is RectTransform rect)
            rect.position = new Vector3(Screen.width * 0.5f, Screen.height * 0.5f, 0f);

        if (hud.crosshairLocked != null && hud.crosshairLocked.alpha != 0f)
            hud.crosshairLocked.alpha = 0f;
    }

    private void CleanupSilent()
    {
        armed = false;
        drawing = false;
        reloading = false;

        if (weaponInstance != null)
            Destroy(weaponInstance);
        weaponInstance = null;
        muzzle = null;

        if (tracerRoutine != null)
        {
            try { StopCoroutine(tracerRoutine); } catch (System.Exception) { }
            tracerRoutine = null;
        }
        if (tracer != null)
            tracer.enabled = false;
        if (muzzleFlash != null)
            muzzleFlash.enabled = false;

        UpdateCrosshair(false, null);
    }

    // ---- Save / load (GalaxySaveManager) ----

    public FootWeaponAmmoEntry[] ExportAmmo()
    {
        List<FootWeaponAmmoEntry> list = new List<FootWeaponAmmoEntry>();
        foreach (KeyValuePair<string, AmmoState> kv in ammo)
        {
            list.Add(new FootWeaponAmmoEntry
            {
                type = kv.Key,
                magazine = kv.Value.magazine,
                reserve = kv.Value.reserve
            });
        }
        return list.ToArray();
    }

    public string[] ExportUnlocked()
    {
        List<string> list = new List<string>(unlocked);
        return list.ToArray();
    }

    public void ImportAmmo(string equipped, FootWeaponAmmoEntry[] saved, string[] unlockedWeapons)
    {
        LoadCatalog();

        unlocked.Clear();
        if (unlockedWeapons != null)
        {
            foreach (string id in unlockedWeapons)
            {
                if (string.IsNullOrEmpty(id) == false && catalog.ContainsKey(id))
                    unlocked.Add(id);
            }
        }

        if (string.IsNullOrEmpty(equipped) == false && catalog.ContainsKey(equipped))
            equippedId = equipped;
        if (catalog.ContainsKey(defaultWeaponId))
            unlocked.Add(defaultWeaponId);

        if (saved != null)
        {
            foreach (FootWeaponAmmoEntry entry in saved)
            {
                if (entry == null || string.IsNullOrEmpty(entry.type))
                    continue;
                if (catalog.ContainsKey(entry.type) == false)
                    continue;
                ammo[entry.type] = new AmmoState
                {
                    magazine = Mathf.Max(0, entry.magazine),
                    reserve = entry.reserve
                };
                unlocked.Add(entry.type);
            }
        }
    }

    private AmmoState GetAmmo(string id)
    {
        AmmoState state;
        if (ammo.TryGetValue(id, out state) && state != null)
            return state;

        FootWeaponType def;
        if (catalog.TryGetValue(id, out def) && def != null)
        {
            state = new AmmoState { magazine = def.magazineSize, reserve = def.startReserve };
            ammo[id] = state;
            return state;
        }

        state = new AmmoState { magazine = 20, reserve = 60 };
        ammo[id] = state;
        return state;
    }

    // ---- Shared bolt pipeline (same look as walkers/ships) ----

    private void EnsureBoltSystem(FootWeaponType def)
    {
        if (bolts != null)
            return;

        GameObject laserGO = Resources.Load(OGGetAddress.particles + "models/laser") as GameObject;
        if (laserGO == null || laserGO.GetComponent<MeshFilter>() == null)
            return;

        Mesh laserMesh = laserGO.GetComponent<MeshFilter>().sharedMesh;
        Material redMat = Resources.Load(OGGetAddress.particles + "materials/laser_material_red") as Material;
        Material greenMat = Resources.Load(OGGetAddress.particles + "materials/laser_material_green") as Material;
        Material yellowMat = Resources.Load(OGGetAddress.particles + "materials/laser_material_yellow") as Material;
        redLight = Resources.Load(OGGetAddress.particles + "lights/laser_light_red") as GameObject;
        greenLight = Resources.Load(OGGetAddress.particles + "lights/laser_light_green") as GameObject;
        yellowLight = Resources.Load(OGGetAddress.particles + "lights/laser_light_yellow") as GameObject;

        Scene scene = SceneFunctions.GetScene();
        Transform sceneRoot = scene != null ? scene.transform : null;

        GameObject anchor = GameObject.Find("laserparticleanchor");
        if (anchor == null)
        {
            anchor = new GameObject("laserparticleanchor");
            if (sceneRoot != null)
                anchor.transform.SetParent(sceneRoot);
        }

        GameObject psGO = new GameObject("footlaser_" + gameObject.name);
        psGO.transform.SetParent(anchor.transform);
        ParticleSystem ps = psGO.AddComponent<ParticleSystem>();
        ParticleSystemRenderer renderer = psGO.GetComponent<ParticleSystemRenderer>();
        bolts = ps;
        boltRenderer = renderer;

        var main = ps.main;
        main.simulationSpace = ParticleSystemSimulationSpace.Custom;
        if (sceneRoot != null)
            main.customSimulationSpace = sceneRoot;
        // Escala a pie: rayo lento estilo cine para que se vea viajar
        // (a 160 m/s avanza ~2.7 m por fotograma y a corta distancia nace
        // directamente en el objetivo sin verse salir del arma).
        float speed = def != null && def.boltSpeed > 0f ? def.boltSpeed : 60f;
        main.startLifetime = 3f;
        float range = def != null && def.range > 0f ? def.range : aimDistance;
        if (speed > 0f)
            main.startLifetime = range / speed + 0.5f;
        main.startSize3D = true;
        main.startSizeX = 0.12f;
        main.startSizeY = 0.12f;
        main.startSizeZ = 1.2f;
        main.startSpeed = speed;
        main.loop = false;
        main.playOnAwake = false;

        var emission = ps.emission;
        emission.enabled = true;
        emission.rateOverTime = 0;
        emission.SetBursts(new ParticleSystem.Burst[] { new ParticleSystem.Burst(0f, 1) });

        var shape = ps.shape;
        shape.enabled = true;
        shape.scale = new Vector3(0, 0, 0);
        shape.shapeType = ParticleSystemShapeType.Rectangle;

        var velocity = ps.inheritVelocity;
        velocity.enabled = true;
        velocity.mode = ParticleSystemInheritVelocityMode.Initial;
        velocity.curveMultiplier = 0.0001f;

        var lights = ps.lights;
        lights.enabled = true;

        var collision = ps.collision;
        collision.enabled = true;
        collision.type = ParticleSystemCollisionType.World;
        collision.bounce = 0;
        collision.lifetimeLoss = 1;
        collision.sendCollisionMessages = true;
        try
        {
            collision.collidesWith = LayerMask.GetMask("collision_player", "collision_asteroid",
                "collision01", "collision02", "collision03", "collision04", "collision05",
                "collision06", "collision07", "collision08", "collision09", "collision10",
                "collision11", "collision12", "collision13", "collision14", "collision15",
                "collision16", "invisible");
        }
        catch (System.Exception) { }

        renderer.renderMode = ParticleSystemRenderMode.Mesh;
        renderer.alignment = ParticleSystemRenderSpace.Velocity;
        renderer.mesh = laserMesh;
        renderer.material = redMat != null ? redMat : greenMat != null ? greenMat : yellowMat;

        if (scene != null)
        {
            if (scene.lasersPool == null)
                scene.lasersPool = new List<GameObject>();
            scene.lasersPool.Add(psGO);
        }

        ps.Stop();
    }

    private void ApplyBoltLook(string boltColor)
    {
        if (boltRenderer == null || bolts == null)
            return;

        Material redMat = Resources.Load(OGGetAddress.particles + "materials/laser_material_red") as Material;
        Material greenMat = Resources.Load(OGGetAddress.particles + "materials/laser_material_green") as Material;
        Material yellowMat = Resources.Load(OGGetAddress.particles + "materials/laser_material_yellow") as Material;

        var lights = bolts.lights;
        if (string.Equals(boltColor, "green", System.StringComparison.OrdinalIgnoreCase)
            || string.Equals(boltColor, "ion", System.StringComparison.OrdinalIgnoreCase))
        {
            if (greenMat != null)
                boltRenderer.material = greenMat;
            if (greenLight != null && greenLight.GetComponent<Light>() != null)
                lights.light = greenLight.GetComponent<Light>();
        }
        else if (string.Equals(boltColor, "yellow", System.StringComparison.OrdinalIgnoreCase)
            || string.Equals(boltColor, "plasma", System.StringComparison.OrdinalIgnoreCase))
        {
            if (yellowMat != null)
                boltRenderer.material = yellowMat;
            if (yellowLight != null && yellowLight.GetComponent<Light>() != null)
                lights.light = yellowLight.GetComponent<Light>();
        }
        else
        {
            if (redMat != null)
                boltRenderer.material = redMat;
            if (redLight != null && redLight.GetComponent<Light>() != null)
                lights.light = redLight.GetComponent<Light>();
        }
    }

    private static int BoltColorToInt(string boltColor)
    {
        if (string.Equals(boltColor, "green", System.StringComparison.OrdinalIgnoreCase)
            || string.Equals(boltColor, "ion", System.StringComparison.OrdinalIgnoreCase))
            return 1;
        if (string.Equals(boltColor, "yellow", System.StringComparison.OrdinalIgnoreCase)
            || string.Equals(boltColor, "plasma", System.StringComparison.OrdinalIgnoreCase))
            return 2;
        return 0;
    }

    private static Color BoltTint(string boltColor)
    {
        if (string.Equals(boltColor, "green", System.StringComparison.OrdinalIgnoreCase)
            || string.Equals(boltColor, "ion", System.StringComparison.OrdinalIgnoreCase))
            return new Color(0.5f, 1f, 0.65f, 1f);
        if (string.Equals(boltColor, "yellow", System.StringComparison.OrdinalIgnoreCase)
            || string.Equals(boltColor, "plasma", System.StringComparison.OrdinalIgnoreCase))
            return new Color(1f, 0.8f, 0.35f, 1f);
        return new Color(1f, 0.45f, 0.4f, 1f);
    }

    // Linea boca->impacto unos milisegundos + fogonazo en la boca. La
    // trazadora usa el mismo material del rayo (compartido, no se tife:
    // se asigna el rojo/verde/amarillo segun el arma) y se apaga
    // encogiendo el ancho, sin tocar el alpha del material.
    private void ShowTracerFx(Vector3 from, Vector3 to, FootWeaponType def)
    {
        EnsureTracerFx();

        if (tracer == null)
            return;

        string color = def != null ? def.boltColor : "red";
        Material mat = BoltMaterial(color);
        if (mat != null)
            tracer.material = mat;

        tracer.positionCount = 2;
        tracer.SetPosition(0, from);
        tracer.SetPosition(1, to);
        tracer.startWidth = 0.07f;
        tracer.endWidth = 0.07f;
        tracer.enabled = true;

        if (muzzleFlash != null)
        {
            muzzleFlash.transform.position = from;
            muzzleFlash.color = BoltTint(color);
            muzzleFlash.enabled = true;
        }

        if (tracerRoutine != null)
        {
            try { StopCoroutine(tracerRoutine); } catch (System.Exception) { }
            tracerRoutine = null;
        }

        tracerRoutine = StartCoroutine(TracerFadeRoutine());
    }

    private void EnsureTracerFx()
    {
        if (tracer != null && muzzleFlash != null)
            return;

        Scene scene = SceneFunctions.GetScene();
        Transform sceneRoot = scene != null ? scene.transform : null;

        GameObject anchor = GameObject.Find("laserparticleanchor");
        if (anchor == null)
        {
            anchor = new GameObject("laserparticleanchor");
            if (sceneRoot != null)
                anchor.transform.SetParent(sceneRoot);
        }

        if (tracer == null)
        {
            GameObject go = new GameObject("footTracer");
            go.transform.SetParent(anchor.transform);
            tracer = go.AddComponent<LineRenderer>();
            tracer.positionCount = 2;
            tracer.startWidth = 0.07f;
            tracer.endWidth = 0.07f;
            tracer.useWorldSpace = true;
            tracer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            tracer.receiveShadows = false;
            tracer.enabled = false;
        }

        if (muzzleFlash == null)
        {
            GameObject go = new GameObject("footMuzzleFlash");
            go.transform.SetParent(anchor.transform);
            muzzleFlash = go.AddComponent<Light>();
            muzzleFlash.type = LightType.Point;
            muzzleFlash.range = 7f;
            muzzleFlash.intensity = 6f;
            muzzleFlash.shadows = LightShadows.None;
            muzzleFlash.enabled = false;
        }
    }

    private IEnumerator TracerFadeRoutine()
    {
        float duration = 0.09f;
        float t = 0f;

        while (t < 1f)
        {
            t += Time.deltaTime / duration;
            float w = 0.07f * Mathf.Max(0f, 1f - t);

            if (tracer != null)
            {
                tracer.startWidth = w;
                tracer.endWidth = w;
            }

            yield return null;
        }

        if (tracer != null)
            tracer.enabled = false;
        if (muzzleFlash != null)
            muzzleFlash.enabled = false;

        tracerRoutine = null;
    }

    private static Material BoltMaterial(string boltColor)
    {
        if (string.Equals(boltColor, "green", System.StringComparison.OrdinalIgnoreCase)
            || string.Equals(boltColor, "ion", System.StringComparison.OrdinalIgnoreCase))
        {
            return Resources.Load(OGGetAddress.particles + "materials/laser_material_green") as Material;
        }
        if (string.Equals(boltColor, "yellow", System.StringComparison.OrdinalIgnoreCase)
            || string.Equals(boltColor, "plasma", System.StringComparison.OrdinalIgnoreCase))
        {
            return Resources.Load(OGGetAddress.particles + "materials/laser_material_yellow") as Material;
        }
        return Resources.Load(OGGetAddress.particles + "materials/laser_material_red") as Material;
    }

    private static bool HasState(Animator animator, string stateName)
    {
        if (animator == null || string.IsNullOrEmpty(stateName))
            return false;
        try { return animator.HasState(0, Animator.StringToHash(stateName)); }
        catch (System.Exception) { return false; }
    }

    private static Transform FindDeepChild(Transform parent, string name)
    {
        if (parent == null || string.IsNullOrEmpty(name))
            return null;

        foreach (Transform child in parent)
        {
            if (string.Equals(child.name, name, System.StringComparison.OrdinalIgnoreCase))
                return child;
        }

        foreach (Transform child in parent)
        {
            Transform found = FindDeepChild(child, name);
            if (found != null)
                return found;
        }

        return null;
    }

    private void PlayClip(GroundCharacterController walker, string clip, float volume)
    {
        if (string.IsNullOrEmpty(clip))
            return;
        Vector3 pos = walker != null && walker.CharacterObject != null
            ? walker.CharacterObject.transform.position
            : transform.position;
        PlayClipAt(clip, pos, volume);
    }

    private void PlayClipOnFoot(string clip, float volume)
    {
        if (string.IsNullOrEmpty(clip))
            return;
        GroundCharacterController walker = GroundCharacterController.Instance;
        Vector3 pos = walker != null && walker.CharacterObject != null
            ? walker.CharacterObject.transform.position
            : transform.position;
        PlayClipAt(clip, pos, volume);
    }

    private static void PlayClipAt(string clip, Vector3 pos, float volume)
    {
        try
        {
            Audio audioManager = AudioFunctions.GetAudioManager();
            if (audioManager != null)
                AudioFunctions.PlayAudioClip(audioManager, clip, "External", pos, 0, 1, 120, volume);
        }
        catch (System.Exception) { }
    }

    private static void Log(string message)
    {
        try { HudFunctions.AddToMissionLog(message); }
        catch (System.Exception) { Debug.Log("[FootWeapon] " + message); }
    }
}
