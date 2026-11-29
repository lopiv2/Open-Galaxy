using System.Collections;
using System.Collections.Generic;
using UnityEngine;

// Ambient desert fauna herds (banthas on Tatooine).
// Each entry in the "creatures" block of PlanetPOIs.json is one herd: a
// random size between herdMin and herdMax, spawned inside herdRadius around
// (x, z). Every herd is driven as a single entity: the herd picks one shared
// roaming target and all its members walk towards it in the same direction,
// keeping their formation slot and following the terrain. The walk cycle is
// wired in the prefab, so the runtime only moves and rotates the herd members.
public class PlanetCreatures : MonoBehaviour
{
    // One herd: a shared roaming target plus the members walking towards it.
    private class Herd
    {
        public Vector3 home;
        public Vector3 position;
        public Vector3 target;
        public Vector3 dir;
        public float wanderRadius;
        public float speed;
        public System.Random rng;
    }

    // One configured creature type in a herd, paired with its loaded prefab.
    private class CreatureEntry
    {
        public PlanetPOICreatureMember config;
        public GameObject prefab;
        public string name;
    }

    private class HerdMember
    {
        public Transform transform;
        public Herd herd;
        // Formation slot relative to the herd position. Constant in world
        // space, so the whole herd translates in the same direction.
        public Vector3 offset;
        public float groundY;
        public float groundOffset;
        public float groundTimer;
        // Vocalization settings are per creature type, not per herd.
        public string[] sounds = new string[0];
        public float soundMinInterval = 8f;
        public float soundMaxInterval = 22f;
        public float soundDistance = 150f;
        public float soundVolume = 0.7f;
        // Countdown to this member's next vocalization.
        public float soundTimer;
        // Same footprint system as the main character (may be null).
        public GroundFootprints footprints;
    }

    private readonly List<Herd> herds = new List<Herd>();
    private readonly List<HerdMember> members = new List<HerdMember>();
    private readonly List<GameObject> spawned = new List<GameObject>();

    // Called by PlanetNavigation once the planet scene is ready. The manager
    // is parented to the navigation object so it is destroyed on planet exit.
    public static void Begin(Transform parent, Scene scene, PlanetPOILocation location)
    {
        if (scene == null || location == null || location.creatures == null || location.creatures.Length == 0)
        {
            return;
        }

        GameObject go = new GameObject("PlanetCreatures");
        go.transform.SetParent(parent, false);
        go.transform.localPosition = Vector3.zero;

        PlanetCreatures creatures = go.AddComponent<PlanetCreatures>();
        creatures.StartCoroutine(creatures.SpawnHerds(location));
    }

    private IEnumerator SpawnHerds(PlanetPOILocation location)
    {
        foreach (PlanetPOICreature herd in location.creatures)
        {
            if (herd == null || herd.GetPrefabs().Length == 0)
            {
                continue;
            }

            yield return StartCoroutine(SpawnHerd(herd));
        }
    }

    private IEnumerator SpawnHerd(PlanetPOICreature herd)
    {
        PlanetPOICreatureMember[] creatureTypes = herd != null ? herd.GetMembers() : new PlanetPOICreatureMember[0];

        if (creatureTypes.Length == 0)
        {
            Debug.LogWarning("[PlanetCreatures] Herd has no creature types, skipped.");
            yield break;
        }

        // Load every configured type; a missing prefab is skipped so one
        // typo does not kill the whole herd. The herd still roams as one.
        List<CreatureEntry> entries = new List<CreatureEntry>(creatureTypes.Length);
        int[] entryByType = new int[creatureTypes.Length];

        for (int i = 0; i < creatureTypes.Length; i++)
        {
            entryByType[i] = -1;
            PlanetPOICreatureMember config = creatureTypes[i];
            GameObject found = Resources.Load<GameObject>("objects/creatures/" + config.prefab);

            if (found == null)
            {
                Debug.LogWarning("[PlanetCreatures] Creature prefab not found: " + config.prefab);
                continue;
            }

            CreatureEntry entry = new CreatureEntry();
            entry.config = config;
            entry.prefab = found;
            entry.name = config.prefab;
            entryByType[i] = entries.Count;
            entries.Add(entry);
        }

        if (entries.Count == 0)
        {
            Debug.LogWarning("[PlanetCreatures] No valid prefab for herd, skipped.");
            yield break;
        }

        // Weights come from the data; drop types whose prefab failed to load.
        List<int> spawnRoster = new List<int>();
        int[] weightedRoster = herd.GetSpawnRoster();

        foreach (int typeIndex in weightedRoster)
        {
            if (typeIndex >= 0 && typeIndex < entryByType.Length && entryByType[typeIndex] >= 0)
                spawnRoster.Add(entryByType[typeIndex]);
        }

        if (spawnRoster.Count == 0)
        {
            yield break;
        }

        Scene scene = SceneFunctions.GetScene();

        if (scene == null)
        {
            yield break;
        }

        System.Random rng = new System.Random(herd.seed);
        int min = Mathf.Max(1, herd.herdMin);
        int max = Mathf.Max(min, herd.herdMax);
        // Inclusive random herd size (3-6 by default).
        int count = min + rng.Next(max - min + 1);
        float herdRadius = Mathf.Max(herd.herdRadius, 1f);
        float wanderRadius = Mathf.Max(herd.wanderRadius, herdRadius);
        float speed = herd.speed <= 0f ? 2.2f : herd.speed;
        // Per-prefab base rotation: Banthas and humanoids face different
        // ways in bind pose, so each member keeps its own prefab's yaw.
        Quaternion[] baseRotations = new Quaternion[entries.Count];

        for (int p = 0; p < entries.Count; p++)
            baseRotations[p] = entries[p].prefab.transform.localRotation;

        Vector3 home = new Vector3(scene.transform.position.x + herd.x, 0f, scene.transform.position.z + herd.z);

        // Wait for the tiles under the herd before placing the first member.
        float groundY = float.NaN;
        float waited = 0f;

        while (float.IsNaN(groundY) && waited < 30f)
        {
            groundY = SampleGroundHeight(home);
            if (float.IsNaN(groundY))
            {
                waited += 0.5f;
                yield return new WaitForSeconds(0.5f);
                scene = SceneFunctions.GetScene();

                if (scene == null)
                {
                    yield break;
                }
            }
        }

        if (float.IsNaN(groundY))
        {
            Debug.LogWarning("[PlanetCreatures] No ground for herd " + herd.GetDisplayName() + ", skipped.");
            yield break;
        }

        // Pick the spawn layout first so the herd has one shared centre from
        // the very first frame; every member then walks the same way.
        System.Random layoutRng = new System.Random(herd.seed * 31 + 7);
        List<Vector3> spawnPoints = new List<Vector3>(count);
        Vector3 centroid = Vector3.zero;

        for (int i = 0; i < count; i++)
        {
            Vector3 point = PickSpawnPoint(home, herdRadius, layoutRng);
            spawnPoints.Add(point);
            centroid += point;
        }

        centroid /= count;
        centroid.y = home.y;

        Herd herdGroup = new Herd();
        herdGroup.home = home;
        herdGroup.position = centroid;
        herdGroup.target = centroid;
        herdGroup.dir = Vector3.forward;
        herdGroup.wanderRadius = wanderRadius;
        herdGroup.speed = speed;
        herdGroup.rng = new System.Random(herd.seed * 7919 + 13);
        PickHerdTarget(herdGroup);

        // Round-robin over the weighted roster with a random start offset:
        // every configured type appears at least once when count allows it.
        int startOffset = spawnRoster.Count > 1 ? rng.Next(spawnRoster.Count) : 0;

        for (int i = 0; i < count; i++)
        {
            Vector3 spawn = spawnPoints[i];
            float spawnGround = SampleGroundHeight(spawn);

            if (float.IsNaN(spawnGround))
            {
                spawnGround = groundY;
            }

            int entryIndex = spawnRoster[(startOffset + i) % spawnRoster.Count];
            CreatureEntry entry = entries[entryIndex];
            GameObject memberPrefab = entry.prefab;
            string prefabName = entry.name;
            PlanetPOICreatureMember config = entry.config;
            Quaternion memberBaseRotation = baseRotations[entryIndex];

            GameObject go = Instantiate(memberPrefab);
            go.name = "Creature_" + prefabName + "_" + i;
            go.transform.SetParent(scene.transform, true);
            go.transform.position = new Vector3(spawn.x, spawnGround, spawn.z);
            go.transform.localRotation = Quaternion.Euler(0f, (float)(rng.NextDouble() * 360.0), 0f) * memberBaseRotation;
            spawned.Add(go);

            // Feet exactly on the sampled ground, measured on the live
            // skinned bounds (bind-pose bounds lie for re-scaled prefabs).
            SnapToGround(go, spawnGround);

            // Footprints with the same logic as the main character.
            GroundFootprints prints = null;

            if (config.footprints)
            {
                prints = go.AddComponent<GroundFootprints>();
                prints.stepDistance = Mathf.Max(0.2f, config.footprintStepDistance);
                prints.size = Mathf.Max(0.05f, config.footprintSize);
                prints.footstepAudioEnabled = config.footprintSounds;

                if (string.IsNullOrEmpty(config.footprintTexture) == false)
                    prints.textureResourcePath = config.footprintTexture;
                if (string.IsNullOrEmpty(config.footprintNormalTexture) == false)
                    prints.normalTextureResourcePath = config.footprintNormalTexture;

                prints.ResetTracking(go.transform.position);
            }

            Animator animator = go.GetComponentInChildren<Animator>(true);

            if (animator != null)
            {
                // Desync the herd and vary the gait a little.
                float phase = (float)rng.NextDouble();

                try
                {
                    if (animator.HasState(0, Animator.StringToHash("Unreal Take")))
                    {
                        animator.Play("Unreal Take", 0, phase);
                    }
                    else
                    {
                        // Locomotion state machines (e.g. TuskenRaider):
                        // drive the blend by herd pace and start mid-stride
                        // so members do not walk in lockstep.
                        if (HasParameter(animator, "Speed"))
                            animator.SetFloat("Speed", speed);
                        if (HasParameter(animator, "IsRunning"))
                            animator.SetBool("IsRunning", speed >= 4f);

                        if (speed >= 4f && animator.HasState(0, Animator.StringToHash("Run")))
                            animator.Play("Run", 0, phase);
                        else if (animator.HasState(0, Animator.StringToHash("Walk")))
                            animator.Play("Walk", 0, phase);
                    }
                }
                catch (System.Exception)
                {
                    // Best-effort posing only.
                }

                animator.speed = 0.9f + (float)rng.NextDouble() * 0.2f;
            }

            HerdMember member = new HerdMember();
            member.transform = go.transform;
            member.herd = herdGroup;
            member.offset = new Vector3(spawn.x - herdGroup.position.x, 0f, spawn.z - herdGroup.position.z);
            member.groundY = spawnGround;
            member.groundOffset = 0f;
            member.groundTimer = (float)rng.NextDouble() * 0.3f;
            member.sounds = config.GetSounds();
            member.soundMinInterval = Mathf.Max(1f, config.soundMinInterval);
            member.soundMaxInterval = Mathf.Max(member.soundMinInterval, config.soundMaxInterval);
            member.soundDistance = Mathf.Max(10f, config.soundDistance);
            member.soundVolume = Mathf.Clamp01(config.soundVolume);
            member.soundTimer = member.soundMinInterval
                + (float)rng.NextDouble() * (member.soundMaxInterval - member.soundMinInterval);
            member.footprints = prints;
            members.Add(member);
        }

        herds.Add(herdGroup);
    }

    private void Update()
    {
        if (members.Count == 0)
        {
            return;
        }

        if (GalaxyPlanetEntry.IsOnPlanet == false || GalaxyPlanetEntry.IsTransitioning)
        {
            return;
        }

        if (GalaxyMapController.IsMapOpen || GalaxyMapController.IsTraveling)
        {
            return;
        }

        float dt = Time.deltaTime;

        // Advance every herd as a single entity. Members then steer towards
        // their formation slot, so the whole herd walks one shared direction.
        for (int h = 0; h < herds.Count; h++)
        {
            Herd herd = herds[h];
            Vector3 toTarget = herd.target - herd.position;
            toTarget.y = 0f;

            if (toTarget.sqrMagnitude < 9f)
            {
                PickHerdTarget(herd);
                toTarget = herd.target - herd.position;
                toTarget.y = 0f;
            }

            if (toTarget.sqrMagnitude < 0.0001f)
            {
                continue;
            }

            herd.dir = toTarget.normalized;
            herd.position += herd.dir * herd.speed * dt;

            Vector3 fromHome = herd.position - herd.home;
            fromHome.y = 0f;

            if (fromHome.sqrMagnitude > herd.wanderRadius * herd.wanderRadius)
            {
                herd.position = herd.home + fromHome.normalized * herd.wanderRadius;
                PickHerdTarget(herd);
            }
        }

        for (int i = 0; i < members.Count; i++)
        {
            HerdMember m = members[i];

            if (m.transform == null || m.herd == null)
            {
                continue;
            }

            Vector3 position = m.transform.position;
            Herd herd = m.herd;
            Vector3 slot = herd.position + m.offset;
            Vector3 toSlot = slot - position;
            toSlot.y = 0f;
            float slotDistance = toSlot.magnitude;
            Vector3 desired = herd.dir;

            if (slotDistance > 0.75f)
            {
                Vector3 towardSlot = toSlot / slotDistance;
                // Bias towards the shared heading so a member that overshoots
                // its slot keeps walking with the herd instead of turning back.
                Vector3 blended = (towardSlot + herd.dir * 0.5f).normalized;

                if (Vector3.Dot(blended, herd.dir) >= 0.25f)
                {
                    desired = blended;
                }
            }

            // Soft separation so herd members do not stack on each other.
            Vector3 separation = Vector3.zero;

            for (int j = 0; j < members.Count; j++)
            {
                if (j == i || members[j].transform == null)
                {
                    continue;
                }

                Vector3 away = position - members[j].transform.position;
                away.y = 0f;
                float sq = away.sqrMagnitude;

                if (sq > 0.0001f && sq < 9f)
                {
                    separation += away.normalized * (3f - Mathf.Sqrt(sq));
                }
            }

            if (separation.sqrMagnitude > 0.0001f)
            {
                desired = (desired + separation * 0.6f).normalized;
            }

            if (desired.sqrMagnitude > 0.001f)
            {
                Quaternion targetRotation = Quaternion.LookRotation(desired, Vector3.up);
                m.transform.rotation = Quaternion.RotateTowards(m.transform.rotation, targetRotation, 45f * dt);

                Vector3 forward = m.transform.forward;
                forward.y = 0f;

                if (forward.sqrMagnitude > 0.001f)
                {
                    // Everyone keeps the herd pace; only members that fell
                    // behind their slot speed up a little to rejoin.
                    float speed = herd.speed;
                    float along = Vector3.Dot(toSlot, herd.dir);

                    if (along > 1f)
                    {
                        speed += Mathf.Min(herd.speed * 0.6f, along * 0.5f);
                    }

                    position += forward.normalized * speed * dt;
                }
            }

            // Terrain follow at ~4 Hz, smoothed between samples.
            m.groundTimer -= dt;

            if (m.groundTimer <= 0f)
            {
                m.groundTimer = 0.25f;
                float ground = SampleGroundHeight(position);

                if (float.IsNaN(ground) == false)
                {
                    m.groundY = ground;
                }
            }

            position.y = Mathf.Lerp(position.y, m.groundY + m.groundOffset, 1f - Mathf.Exp(-10f * dt));
            m.transform.position = position;

            // Footprints with the same logic as the main character.
            if (m.footprints != null)
            {
                Vector3 flatForward = m.transform.forward;
                flatForward.y = 0f;
                m.footprints.NotifyMove(position, flatForward,
                    desired.sqrMagnitude > 0.001f, false);
            }

            // Ambient vocalizations: each creature type uses its own clips
            // and pacing. Distance culling happens inside PlayAudioClip.
            if (m.sounds != null && m.sounds.Length > 0)
            {
                m.soundTimer -= dt;

                if (m.soundTimer <= 0f)
                {
                    m.soundTimer = m.soundMinInterval
                        + UnityEngine.Random.value * (m.soundMaxInterval - m.soundMinInterval);
                    string clip = m.sounds[UnityEngine.Random.Range(0, m.sounds.Length)];
                    float pitch = 0.95f + UnityEngine.Random.value * 0.1f;

                    try
                    {
                        AudioFunctions.PlayAudioClip(null, clip, "External",
                            m.transform.position, 1, pitch, m.soundDistance, m.soundVolume);
                    }
                    catch (System.Exception)
                    {
                        // Best-effort ambience only.
                    }
                }
            }
        }
    }

    private void OnDestroy()
    {
        // Planet exit destroys the navigation object (our parent), so take the
        // herds with it instead of leaving them behind in the scene.
        foreach (GameObject go in spawned)
        {
            if (go != null)
            {
                Destroy(go);
            }
        }

        spawned.Clear();
        members.Clear();
        herds.Clear();
    }

    private static Vector3 PickSpawnPoint(Vector3 home, float radius, System.Random rng)
    {
        double angle = rng.NextDouble() * Mathf.PI * 2.0;
        double distance = radius * Mathf.Sqrt((float)rng.NextDouble());

        return new Vector3(
            home.x + (float)(System.Math.Cos(angle) * distance),
            0f,
            home.z + (float)(System.Math.Sin(angle) * distance));
    }

    private static void PickHerdTarget(Herd herd)
    {
        Vector3 fromHome = herd.position - herd.home;
        fromHome.y = 0f;
        Vector3 heading = herd.target - herd.home;
        heading.y = 0f;

        float baseAngle;

        if (fromHome.sqrMagnitude > herd.wanderRadius * herd.wanderRadius * 0.49f)
        {
            // Close to the edge of the roaming area: head back inwards.
            Vector3 inward = -fromHome.normalized;
            baseAngle = Mathf.Atan2(inward.x, inward.z) + (float)((herd.rng.NextDouble() - 0.5) * Mathf.PI * 0.9);
        }
        else if (heading.sqrMagnitude > 1f)
        {
            // Keep the previous general direction instead of doubling back.
            baseAngle = Mathf.Atan2(heading.x, heading.z) + (float)((herd.rng.NextDouble() - 0.5) * Mathf.PI * 0.8);
        }
        else
        {
            baseAngle = (float)(herd.rng.NextDouble() * Mathf.PI * 2.0);
        }

        float distance = herd.wanderRadius * (0.55f + (float)herd.rng.NextDouble() * 0.45f);
        Vector3 direction = new Vector3(Mathf.Sin(baseAngle), 0f, Mathf.Cos(baseAngle));

        herd.target = herd.home + direction * distance;
        herd.target.y = herd.home.y;
    }

    // Drops the instance so its lowest rendered point sits on groundY.
    // Measured on the live skinned bounds: bind-pose localBounds lie for
    // prefabs whose import scale was fixed at the prefab root (Tusken).
    public static void SnapToGround(GameObject instance, float groundY)
    {
        if (instance == null)
            return;

        float lowest = float.PositiveInfinity;
        bool found = false;
        SkinnedMeshRenderer[] skinned = instance.GetComponentsInChildren<SkinnedMeshRenderer>(true);

        foreach (SkinnedMeshRenderer renderer in skinned)
        {
            if (renderer == null || renderer.bounds.size.sqrMagnitude < 1e-8f)
                continue;

            if (renderer.bounds.min.y < lowest)
            {
                lowest = renderer.bounds.min.y;
                found = true;
            }
        }

        if (found == false)
        {
            MeshRenderer[] meshes = instance.GetComponentsInChildren<MeshRenderer>(true);

            foreach (MeshRenderer renderer in meshes)
            {
                if (renderer == null || renderer.bounds.size.sqrMagnitude < 1e-8f)
                    continue;

                if (renderer.bounds.min.y < lowest)
                {
                    lowest = renderer.bounds.min.y;
                    found = true;
                }
            }
        }

        if (found == false)
        {
            // Last resort: bind-pose estimate from the prefab asset.
            float fallback = GetGroundOffset(instance);
            Vector3 fp = instance.transform.position;
            fp.y += fallback;
            instance.transform.position = fp;
            return;
        }

        Vector3 p = instance.transform.position;
        p.y += groundY - lowest;
        instance.transform.position = p;
    }

    // True when the animator's controller exposes a parameter, so herds
    // can drive locomotion blends without spamming missing-param errors
    // on prefabs whose controller does not define them (e.g. Bantha).
    private static bool HasParameter(Animator animator, string name)
    {
        if (animator == null || string.IsNullOrEmpty(name))
            return false;

        foreach (AnimatorControllerParameter p in animator.parameters)
        {
            if (p != null && p.name == name)
                return true;
        }

        return false;
    }

    // Lifts the prefab so its feet sit exactly on the sampled ground.
    // The model pivot is above the soles, so the renderer min Y is used.
    private static float GetGroundOffset(GameObject prefab)
    {
        SkinnedMeshRenderer[] skinned = prefab.GetComponentsInChildren<SkinnedMeshRenderer>(true);
        bool found = false;
        float lowest = 0f;

        foreach (SkinnedMeshRenderer renderer in skinned)
        {
            if (renderer == null)
            {
                continue;
            }

            Vector3 min = renderer.transform.TransformPoint(renderer.localBounds.min);

            if (found == false)
            {
                lowest = min.y;
                found = true;
            }
            else
            {
                lowest = Mathf.Min(lowest, min.y);
            }
        }

        if (found)
            return -lowest;

        MeshRenderer[] meshes = prefab.GetComponentsInChildren<MeshRenderer>(true);

        foreach (MeshRenderer renderer in meshes)
        {
            if (renderer == null)
                continue;

            MeshFilter filter = renderer.GetComponent<MeshFilter>();

            if (filter == null || filter.sharedMesh == null)
                continue;

            Vector3 min = renderer.transform.TransformPoint(filter.sharedMesh.bounds.min);

            if (found == false)
            {
                lowest = min.y;
                found = true;
            }
            else
            {
                lowest = Mathf.Min(lowest, min.y);
            }
        }

        return found == true ? -lowest : 0.97f;
    }

    // Same rule as the rest of the planet systems: only terrain tiles count.
    private static float SampleGroundHeight(Vector3 worldPosition)
    {
        // Start high enough for the tallest terrain (planet max ~1000 m) even
        // when the probe carries a y of 0 (spawn points use XZ only).
        float probeY = Mathf.Max(worldPosition.y + 400f, 2000f);
        Vector3 origin = new Vector3(worldPosition.x, probeY, worldPosition.z);
        RaycastHit[] hits = Physics.RaycastAll(origin, Vector3.down, probeY + 2000f, ~0, QueryTriggerInteraction.Ignore);
        float best = float.NegativeInfinity;

        foreach (RaycastHit hit in hits)
        {
            if (hit.transform == null || hit.transform.name.StartsWith("Tile_") == false)
            {
                continue;
            }

            if (hit.point.y > best)
            {
                best = hit.point.y;
            }
        }

        return float.IsNegativeInfinity(best) ? float.NaN : best;
    }
}
