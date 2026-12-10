using System;
using UnityEngine;

// M03b - Combat one-shot sounds. Clip names match AudioClip asset names
// (Resources/audio/audioclips), resolved by AudioFunctions at play time.
public static class CombatAudio
{
    public const string PunchClip = "punch_normal";

    public static void PlayPunch(Vector3 pos, float volume = 0.8f)
    {
        PlayPunch(pos, volume, UnityEngine.Random.Range(0.95f, 1.05f));
    }

    public static void PlayPunch(Vector3 pos, float volume, float pitch)
    {
        try
        {
            Audio audioManager = AudioFunctions.GetAudioManager();
            if (audioManager == null)
                return;

            AudioFunctions.PlayAudioClip(audioManager, PunchClip, "External", pos, 1f, pitch, 120f, volume);
        }
        catch (Exception) { }
    }
}
