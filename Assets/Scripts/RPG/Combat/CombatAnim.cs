using System;
using System.Collections;
using UnityEngine;

// M03b - Shared animation helpers for combat one-shots. Every play is
// guarded (missing state = silent no-op) so clips and controllers can grow
// independently of the code. One-shots crossfade back to a locomotion state
// afterwards; the Speed/IsRunning transitions resume the blend from there.
public static class CombatAnim
{
    public static bool HasState(Animator animator, string stateName)
    {
        if (animator == null || string.IsNullOrEmpty(stateName))
            return false;

        try
        {
            int hash = Animator.StringToHash(stateName);
            int layerCount = animator.layerCount;
            for (int layer = 0; layer < layerCount; layer++)
            {
                if (animator.HasState(layer, hash))
                    return true;
            }
        }
        catch (Exception) { }

        return false;
    }

    public static bool HasStateOnLayer(Animator animator, int layer, string stateName)
    {
        if (animator == null || string.IsNullOrEmpty(stateName))
            return false;

        try
        {
            if (layer < 0 || layer >= animator.layerCount)
                return false;
            return animator.HasState(layer, Animator.StringToHash(stateName));
        }
        catch (Exception)
        {
            return false;
        }
    }

    public static int GetAimLayer(Animator animator)
    {
        if (animator == null)
            return -1;

        try
        {
            int layer = animator.GetLayerIndex("Aim");
            if (layer >= 0 && layer < animator.layerCount)
                return layer;
        }
        catch (Exception) { }

        return -1;
    }

    // Plays a one-shot, then crossfades back so locomotion resumes.
    // host: any active MonoBehaviour to run the timer (enemies pass their
    // own FootEnemy; the player passes FootStatusHUD.Instance).
    // stillValid: checked before returning; use it to cancel the return
    // (e.g. the enemy died mid-gesture and a death clip took over).
    public static void PlayOneShot(MonoBehaviour host, Animator animator,
        string state, int layer, float holdSeconds, string backState,
        Func<bool> stillValid = null)
    {
        if (host == null || animator == null || string.IsNullOrEmpty(state))
            return;

        try
        {
            if (layer < 0 || layer >= animator.layerCount)
                layer = 0;
            if (HasStateOnLayer(animator, layer, state) == false)
                return;

            animator.CrossFadeInFixedTime(state, 0.08f, layer);
            host.StartCoroutine(ReturnAfter(host, animator, state, layer, holdSeconds, backState, stillValid));
        }
        catch (Exception) { }
    }

    private static IEnumerator ReturnAfter(MonoBehaviour host, Animator animator,
        string state, int layer, float holdSeconds, string backState,
        Func<bool> stillValid = null)
    {
        yield return new WaitForSeconds(Math.Max(0.1f, holdSeconds));

        try
        {
            if (stillValid != null && stillValid() == false)
                yield break;

            if (animator == null || string.IsNullOrEmpty(backState))
                yield break;
            if (HasStateOnLayer(animator, layer, backState) == false)
                yield break;

            animator.CrossFadeInFixedTime(backState, 0.12f, layer);
        }
        catch (Exception) { }
    }
}
