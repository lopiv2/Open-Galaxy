using System.IO;
using System.Collections;
using System.Collections.Generic;
using UnityEngine.Networking;
using UnityEngine;
using UnityEngine.Audio;

public static class AudioFunctions
{
    private static readonly Dictionary<string, AudioClip> loadedAudioClips =
        new Dictionary<string, AudioClip>(System.StringComparer.Ordinal);

    #region start functions

    //This creates the audio manager and loads all availible audio clips
    public static void CreateAudioManager(string address = "none", bool filesAreExternal = false, bool loadAudioClips = true)
    {
        GameObject audioManagerGO = new GameObject();
        audioManagerGO.name = "Audio Manager";
        Audio audioManager = audioManagerGO.AddComponent<Audio>();
        audioManager.audioMixer = Resources.Load<AudioMixer>(OGGetAddress.audiomixers + "OGAudio");
        audioManager.scene = SceneFunctions.GetScene();

        if (loadAudioClips)
            LoadAudioClips(audioManager);

        if (address != "none")
        {
            Task a = new Task(LoadMissionAudioClips(audioManager, address, filesAreExternal));
        }
    }

    //This loads all the availible audio clips
    public static void LoadAudioClips(Audio audio)
    {
        AudioClip[] audioClips = Resources.LoadAll<AudioClip>(OGGetAddress.audioclips);
        audio.audioClips = new AudioClip[audioClips.Length];
        audio.audioClips = audioClips;
    }

    //This loads all availble mission audio files
    public static IEnumerator LoadMissionAudioClips(Audio audio, string address, bool filesAreExternal = false)
    {
        MissionManager missionManager = MissionFunctions.GetMissionManager();

        if (filesAreExternal == false) //This loads the audio files from the internal mission folder
        {
            AudioClip[] missionAudioClips = Resources.LoadAll<AudioClip>(address);
            audio.missionAudioClips = missionAudioClips;
        }
        else //This loads the audio files from the external mission folder
        {
            var info = new DirectoryInfo(address);

            if (info.Exists == true)
            {
                var fileInfo = info.GetFiles("*.wav");
                List<AudioClip> missionAudioClipsList = new List<AudioClip>();

                foreach (FileInfo file in fileInfo)
                {
                    UnityWebRequest audioFile = UnityWebRequestMultimedia.GetAudioClip(address + string.Format("{0}", file.Name), AudioType.WAV);
                    yield return audioFile.SendWebRequest();

                    if (audioFile.result == UnityWebRequest.Result.ConnectionError)
                    {
                        Debug.Log(audioFile.error);
                        Debug.Log(address + string.Format("{0}", file.Name));
                    }
                    else
                    {
                        AudioClip clip = DownloadHandlerAudioClip.GetContent(audioFile);
                        clip.name = System.IO.Path.GetFileNameWithoutExtension(address + file.Name);
                        missionAudioClipsList.Add(clip);
                    }
                }

                audio.missionAudioClips = missionAudioClipsList.ToArray();
            }
        }   
        
        if(missionManager != null)
        {
            missionManager.audioLoaded = true;
        }
    }

    #endregion

    #region play audio functions

    //This plays the requested sound
    public static AudioSource PlayAudioClip(Audio audioManager, string audioName, string mixer = "external", Vector3 location = new Vector3(), float spatialBlend = 1, float pitch = 1, float distance = 500, float volume = 0.5f, int priority = 128)
    {
        AudioSource audioSource = null;

        if (audioManager == null)
        {
            audioManager = GetAudioManager();
        }

        //This prevents the game from playing audio that's nowhere near the player
        bool dontPlay = false;

        if (audioManager != null)
        {
            if (audioManager.scene != null)
            {

                GameObject mainShip = audioManager.scene.mainShip;

                if (mainShip != null)
                {
                    float tempDistance = Vector3.Distance(location, mainShip.transform.position);

                    if (tempDistance > distance)
                    {
                        dontPlay = true;
                    }

                }
            }

            //This finds and plays the audio clip
            if (dontPlay == false)
            {
                AudioClip audioClip = GetAudioClip(audioManager, audioName);
                audioSource = GetAudioSource(audioManager);

                if (audioClip != null & audioSource != null)
                {
                    audioSource.clip = audioClip;
                    audioSource.pitch = pitch;
                    audioSource.spatialBlend = spatialBlend;
                    audioSource.reverbZoneMix = 1;
                    audioSource.dopplerLevel = 0;
                    audioSource.spread = 45;
                    audioSource.volume = volume;
                    audioSource.maxDistance = distance;
                    audioSource.priority = priority;
                    audioSource.rolloffMode = AudioRolloffMode.Linear;
                    audioSource.loop = false;
                    audioSource.gameObject.transform.position = location;
                    ConnectAudioMixerGroup(audioManager, audioSource, mixer);

                    AudioDistortionFilter audioDistortionFilter = audioSource.gameObject.GetComponent<AudioDistortionFilter>();
                    AudioHighPassFilter audioHighPassFilter = audioSource.gameObject.GetComponent<AudioHighPassFilter>();

                    if (audioDistortionFilter != null)
                    {
                        audioDistortionFilter.enabled = false;
                        audioDistortionFilter.distortionLevel = 0.5f;
                    }

                    if (audioHighPassFilter != null)
                    {
                        audioHighPassFilter.enabled = false;
                        audioHighPassFilter.cutoffFrequency = 4000;
                    }

                    audioSource.Play();

                }

            }
        }

        return audioSource;
    }

    //This plays the requested voice audio file
    public static AudioSource PlayMissionAudioClip(Audio audioManager, string audioName, string mixer = "voice", Vector3 location = new Vector3(), float spatialBlend = 1, float pitch = 1, float distance = 500, float volume = 0.5f, int priority = 128, bool distortion = false, float distortionLevel = 0.5f, bool external = false)
    {
        AudioSource audioSource = null;

        if (audioManager == null)
        {
            audioManager = GetAudioManager();
        }

        //This prevents the game from playing audio that's nowhere near the player
        bool dontPlay = false;

        if (audioManager != null)
        {
            if (audioManager.scene != null)
            {
                GameObject mainShip = audioManager.scene.mainShip;

                if (mainShip != null)
                {
                    float tempDistance = Vector3.Distance(location, mainShip.transform.position);

                    if (tempDistance > distance & spatialBlend > 0)
                    {
                        dontPlay = true;
                    }

                }
            }

            //This finds and plays the audio clip
            if (dontPlay == false)
            {
                AudioClip audioClip = GetMissionAudioClip(audioManager, audioName, external);
                audioSource = GetAudioSource(audioManager);

                if (audioClip != null & audioSource != null)
                {
                    audioSource.clip = audioClip;
                    audioSource.pitch = pitch;
                    audioSource.spatialBlend = spatialBlend;
                    audioSource.reverbZoneMix = 1;
                    audioSource.dopplerLevel = 0;
                    audioSource.spread = 45;
                    audioSource.volume = volume;
                    audioSource.maxDistance = distance;
                    audioSource.priority = priority;
                    audioSource.rolloffMode = AudioRolloffMode.Linear;
                    audioSource.loop = false;
                    audioSource.gameObject.transform.position = location;
                    ConnectAudioMixerGroup(audioManager, audioSource, mixer);

                    AudioDistortionFilter audioDistortionFilter = audioSource.gameObject.GetComponent<AudioDistortionFilter>();
                    AudioHighPassFilter audioHighPassFilter = audioSource.gameObject.GetComponent<AudioHighPassFilter>();

                    if (audioDistortionFilter == null)
                    {
                        audioDistortionFilter = audioSource.gameObject.AddComponent<AudioDistortionFilter>();                      
                    }

                    if (audioHighPassFilter == null)
                    {
                        audioHighPassFilter = audioSource.gameObject.AddComponent<AudioHighPassFilter>();
                    }

                    if (audioDistortionFilter != null)
                    {
                        audioDistortionFilter.enabled = distortion;
                        audioDistortionFilter.distortionLevel = distortionLevel;
                    }

                    if (audioHighPassFilter != null)
                    {
                        audioHighPassFilter.enabled = distortion;
                        audioHighPassFilter.cutoffFrequency = 2000;
                    }

                    audioSource.Play();
                }
            }
        }

        return audioSource;
    }

    //This function specifcally plays engine noise
    public static void PlayEngineNoise_Ship(Ship ship)
    {
        FlightControlSystem_Small flightControl = ship.flightControlSystem_Small;

        float pitch = 1;
        float spatialBlend = 1;
        int priority = 128;
       

        if (ship.isAI == false)
        {
            pitch = (1f / ship.speedRating) * flightControl.thrustSpeed;
            spatialBlend = 0;
            priority = 128;
        }



        if (flightControl.engineAudioSource == null)
        {
            AudioClip audioClip = GetAudioClip(ship.audioManager, ship.engineAudio);
            AudioSource audioSource = GetAudioSource(ship.audioManager);

            if (audioClip != null & audioSource != null)
            {
                flightControl.engineAudioSource = audioSource;
                flightControl.engineAudioSource.clip = audioClip;

                AudioDistortionFilter audioDistortionFilter = audioSource.gameObject.GetComponent<AudioDistortionFilter>();
                AudioHighPassFilter audioHighPassFilter = audioSource.gameObject.GetComponent<AudioHighPassFilter>();

                if (audioDistortionFilter != null)
                {
                    audioDistortionFilter.enabled = false;
                    audioDistortionFilter.distortionLevel = 0.5f;
                }

                if (audioHighPassFilter != null)
                {
                    audioHighPassFilter.enabled = false;
                    audioHighPassFilter.cutoffFrequency = 4000;
                }
            }
        }

        if (flightControl.engineAudioSource != null)
        {
            // Scripted sequences (landing) can fade the engine out smoothly,
            // just like reducing throttle lowers the pitch, but all the way to silence.
            float engineFade = Mathf.Clamp01(flightControl.engineAudioFade);

            if (flightControl.engineAudioPitchOverride >= 0f)
            {
                pitch = Mathf.Max(0f, flightControl.engineAudioPitchOverride);
            }

            flightControl.engineAudioSource.priority = priority;
            flightControl.engineAudioSource.spatialBlend = spatialBlend;
            flightControl.engineAudioSource.pitch = pitch;
            flightControl.engineAudioSource.volume = 0.2f * engineFade;

            if (flightControl.engineAudioSource.isPlaying == false & flightControl.engineAudioSource.enabled == true)
            {
                flightControl.engineAudioSource.reverbZoneMix = 1;
                flightControl.engineAudioSource.dopplerLevel = 0f;
                flightControl.engineAudioSource.spread = 45;
                flightControl.engineAudioSource.maxDistance = 500;
                flightControl.engineAudioSource.rolloffMode = AudioRolloffMode.Linear;
                flightControl.engineAudioSource.loop = true;
                flightControl.engineAudioSource.Play();

                Audio audioManager = GetAudioManager();

                ConnectAudioMixerGroup(audioManager, flightControl.engineAudioSource, "Engine");
            }

            flightControl.engineAudioSource.gameObject.transform.position = ship.transform.position;
        }
    }

    //This function specifcally plays engine noise
    public static void PlayEngineNoise_LargeShip(FlightControlSystem_Large flightControl)
    {
        float pitch = 1;
        float spatialBlend = 1;
        int priority = 128;

        if (flightControl.engineAudioSource == null)
        {
            AudioClip audioClip = GetAudioClip(flightControl.audioManager, flightControl.engineAudio);
            AudioSource audioSource = GetAudioSource(flightControl.audioManager);

            if (audioClip != null & audioSource != null)
            {
                flightControl.engineAudioSource = audioSource;
                flightControl.engineAudioSource.clip = audioClip;

                AudioDistortionFilter audioDistortionFilter = audioSource.gameObject.GetComponent<AudioDistortionFilter>();
                AudioHighPassFilter audioHighPassFilter = audioSource.gameObject.GetComponent<AudioHighPassFilter>();

                if (audioDistortionFilter != null)
                {
                    audioDistortionFilter.enabled = false;
                    audioDistortionFilter.distortionLevel = 0.5f;
                }

                if (audioHighPassFilter != null)
                {
                    audioHighPassFilter.enabled = false;
                    audioHighPassFilter.cutoffFrequency = 4000;
                }
            }
        }

        if (flightControl.engineAudioSource != null)
        {
            flightControl.engineAudioSource.priority = priority;
            flightControl.engineAudioSource.spatialBlend = spatialBlend;
            flightControl.engineAudioSource.pitch = pitch;

            if (flightControl.engineAudioSource.isPlaying == false & flightControl.engineAudioSource.enabled == true)
            {
                flightControl.engineAudioSource.reverbZoneMix = 1;
                flightControl.engineAudioSource.dopplerLevel = 0f;
                flightControl.engineAudioSource.spread = 45;
                flightControl.engineAudioSource.maxDistance = flightControl.ship.shipLength * 1.5f;
                flightControl.engineAudioSource.volume = 0.2f;
                flightControl.engineAudioSource.rolloffMode = AudioRolloffMode.Linear;
                flightControl.engineAudioSource.loop = true;
                flightControl.engineAudioSource.Play();

                Audio audioManager = GetAudioManager();

                ConnectAudioMixerGroup(audioManager, flightControl.engineAudioSource, "Engine");
            }

            flightControl.engineAudioSource.gameObject.transform.position = flightControl.transform.position;
        }
    }

    #endregion

    #region get audio clip and get audio source functions

    //This gets the audio clip to be played
    public static AudioClip GetAudioClip(Audio audioManager, string audioName)
    {
        AudioClip audioClip = null;

        if (string.IsNullOrEmpty(audioName))
            return null;

        if (audioManager != null)
        {
            if (audioManager.audioClips != null)
            {
                foreach (AudioClip tempAudioClip in audioManager.audioClips)
                {
                    if (tempAudioClip != null) 
                    {
                        if (tempAudioClip.name == audioName)
                        {
                            audioClip = tempAudioClip;
                            break;
                        }
                    }
                }
            }
        }     

        // Arena/test sessions can opt out of eagerly loading the entire sound
        // library. Resolve and cache only clips that are actually requested.
        if (audioClip == null)
        {
            if (loadedAudioClips.TryGetValue(audioName, out audioClip))
                return audioClip;

            audioClip = Resources.Load<AudioClip>(OGGetAddress.audioclips + audioName);
            loadedAudioClips[audioName] = audioClip;
        }

        return audioClip;
    }

    //This gets the voice clip to be played
    public static AudioClip GetMissionAudioClip(Audio audioManager, string audioName, bool external)
    {
        AudioClip audioClip = null;

        if (audioManager != null)
        {
            if (external == true)
            {
                if (audioManager.missionAudioClips != null)
                {
                    foreach (AudioClip tempAudioClip in audioManager.missionAudioClips)
                    {
                        if (tempAudioClip != null)
                        {
                            if (tempAudioClip.name == audioName)
                            {
                                audioClip = tempAudioClip;
                                break;
                            }
                        }
                    }
                }
            }
            else
            {
                if (audioManager.audioClips != null)
                {
                    foreach (AudioClip tempAudioClip in audioManager.audioClips)
                    {
                        if (tempAudioClip != null)
                        {
                            if (tempAudioClip.name == audioName)
                            {
                                audioClip = tempAudioClip;
                                break;
                            }
                        }
                    }
                }
            }
        }

        return audioClip;
    }

    //This gets an inactive audio source or makes a new one
    public static AudioSource GetAudioSource(Audio audioManager)
    {
        AudioSource audioSource = null;

        if (audioManager != null)
        {
            if (audioManager.audioSources == null)
            {
                audioManager.audioSources = new List<AudioSource>();
            }

            if (audioManager.audioSources != null)
            {
                // Scene/arena reloads destroy the sources while the manager
                // keeps its list. Calling isPlaying on those throws
                // MissingReferenceException and no clip is ever played (the
                // punch SFX died here), so stale entries are pruned.
                for (int i = audioManager.audioSources.Count - 1; i >= 0; i--)
                {
                    AudioSource tempAudioSource = audioManager.audioSources[i];
                    if (tempAudioSource == null)
                    {
                        audioManager.audioSources.RemoveAt(i);
                        continue;
                    }

                    if (audioSource == null && tempAudioSource.isPlaying == false)
                    {
                        audioSource = tempAudioSource;
                    }
                }
            }

            if (audioSource == null)
            {
                GameObject audioSourceGO = new GameObject();
                audioSourceGO.name = "Audio Source " + Random.Range(1000, 9999);
                audioSource = audioSourceGO.AddComponent<AudioSource>();
                audioSource.playOnAwake = false;
                audioManager.audioSources.Add(audioSource);

                //This creates an anchor for all the laser particle systems
                GameObject audiosouceanchor = GameObject.Find("audiosourceanchor");

                //This sets the anchor for the audio source
                if (audioManager.audioSourceAnchor == null)
                {
                    audioManager.audioSourceAnchor = new GameObject("audiosourceanchor");

                    audioManager.audioSourceAnchor.transform.SetParent(audioManager.scene.transform);
                }

                audioSourceGO.transform.SetParent(audioManager.audioSourceAnchor.transform);
            }
        }

        return audioSource;
    }

    //This gets an inactive audio source or makes a new one
    public static AudioSource GetIndependentAudioSource(Audio audioManager)
    {
        AudioSource audioSource = null;

        if (audioManager.independentAudioSources == null)
        {
            audioManager.independentAudioSources = new List<AudioSource>();
        }


        if (audioManager.independentAudioSources != null)
        {
            GameObject audioSourceGO = new GameObject();
            audioSourceGO.name = "Audio Source " + Random.Range(1000, 9999);
            audioSource = audioSourceGO.AddComponent<AudioSource>();
            audioSource.playOnAwake = false;
            audioManager.independentAudioSources.Add(audioSource);
        }
       
        return audioSource;
    }

    //This returns an audio source connected to the designated mixer group
    public static void ConnectAudioMixerGroup(Audio audioManager, AudioSource audioSource, string audioGroup)
    {
        // The manager/source can already be destroyed while ships finish their
        // Update during mission unload; never let engine noise throw.
        if (audioManager == null || audioSource == null)
            return;

        if (audioManager.audioMixer != null)
        {
            AudioMixerGroup[] groups = audioManager.audioMixer.FindMatchingGroups(audioGroup);

            if (groups.Length > 0)
            {
                audioSource.outputAudioMixerGroup = groups[0];
            }
            else
            {
                Debug.Log("audio group was not found " + audioGroup);

                groups = audioManager.audioMixer.FindMatchingGroups(string.Empty);

                foreach (AudioMixerGroup audioMixerGroup in groups)
                {
                    Debug.Log(audioMixerGroup.name + " exists");
                }
            }
        }
    }

    #endregion

    #region unloading functions

    //This calls all the unloading functions and then destroys the audio manager
    public static void UnloadAudioManager()
    {
        Audio audioManager = GetAudioManager();

        if (audioManager != null)
        {
            DestroyAllAudioSources();
            ClearAudioClipPrefabPools(audioManager);
            GameObject.Destroy(audioManager.gameObject);
        }

    }

    //This clears the clip prefab pool
    public static void ClearAudioClipPrefabPools(Audio audioManager)
    {
        audioManager.audioClips = null;
    }

    //This clears all the current audio sources
    public static void DestroyAllAudioSources()
    {
        AudioSource[] audioSources = GameObject.FindObjectsByType<AudioSource>(FindObjectsInactive.Exclude);

        foreach (AudioSource audioSource in audioSources)
        {
            if (audioSource.gameObject.name != "Menu")
            {
                GameObject.Destroy(audioSource.gameObject);
            }
        }
    }

    #endregion

    #region audio utilities

    //This mutes the selected audio source
    public static void MuteSelectedAudio(string groupName)
    {
        Audio audioManager = GetAudioManager();

        //This saves the volume value of the selected group and then sets it to -80
        if (groupName == "voicevolume")
        {
            audioManager.audioMixer.GetFloat(groupName, out audioManager.voiceSavedVolume);
            audioManager.audioMixer.SetFloat(groupName, -80);
        }
        else if(groupName == "cockpitvolume")
        {
            audioManager.audioMixer.GetFloat(groupName, out audioManager.cockpitSavedVolume);
            audioManager.audioMixer.SetFloat(groupName, -80);
        }
        else if (groupName == "externalvolume")
        {
            audioManager.audioMixer.GetFloat(groupName, out audioManager.externalSavedVolume);
            audioManager.audioMixer.SetFloat(groupName, -80);
        }
        else if (groupName == "enginevolume")
        {
            audioManager.audioMixer.GetFloat(groupName, out audioManager.engineSavedVolume);
            audioManager.audioMixer.SetFloat(groupName, -80);
        }
        else if (groupName == "explosionsvolume")
        {
            audioManager.audioMixer.GetFloat(groupName, out audioManager.explosionsSavedVolume);
            audioManager.audioMixer.SetFloat(groupName, -80);
        }
        else if (groupName == "uivolume")
        {
            audioManager.audioMixer.GetFloat(groupName, out audioManager.explosionsSavedVolume);
            audioManager.audioMixer.SetFloat(groupName, -80);
        }
    }

    //This unmutes selected audio
    public static void UnmuteSelectedAudio(string groupName)
    {
        Audio audioManager = GetAudioManager();

        //This saves the volume value of the selected group and then sets it to -80
        if (groupName == "voicevolume")
        {
            audioManager.audioMixer.SetFloat(groupName, audioManager.voiceSavedVolume);
        }
        else if (groupName == "cockpitvolume")
        {
            audioManager.audioMixer.SetFloat(groupName, audioManager.cockpitSavedVolume);
        }
        else if (groupName == "externalvolume")
        {
            audioManager.audioMixer.SetFloat(groupName, audioManager.externalSavedVolume);
        }
        else if (groupName == "enginevolume")
        {
            audioManager.audioMixer.SetFloat(groupName, audioManager.engineSavedVolume);
        }
        else if (groupName == "explosionsvolume")
        {
            audioManager.audioMixer.SetFloat(groupName, audioManager.explosionsSavedVolume);
        }
        else if (groupName == "uivolume")
        {
            audioManager.audioMixer.SetFloat(groupName, audioManager.explosionsSavedVolume);
        }
    }

    //This stops all audio sources from playing
    public static void StopAudioSources(Audio audioManager)
    {
        foreach (AudioSource audioSource in audioManager.audioSources)
        {
            if (audioSource == null)
                continue;

            if (audioSource.isPlaying == true)
            {
                audioSource.Stop();
            }
        }
    }

    //This Get the scene manager
    public static void GetScene(Audio audioManager)
    {
        if (audioManager.scene == null)
        {
            audioManager.scene = GameObject.FindAnyObjectByType<Scene>();
        }
    }

    //This gets the AudioManager
    public static Audio GetAudioManager()
    {
        Audio audio;

        audio = GameObject.FindAnyObjectByType<Audio>();

        return audio;
    }

    #endregion
}
