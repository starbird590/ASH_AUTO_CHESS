using UnityEngine;
using UnityEngine.Scripting;

[Preserve]
public sealed class WebGLAudioUnlocker : MonoBehaviour
{
#if UNITY_WEBGL && !UNITY_EDITOR
    private bool isUnlocked;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void CreateInstance()
    {
        if (FindObjectOfType<WebGLAudioUnlocker>() != null)
        {
            return;
        }

        GameObject unlockerObject = new GameObject(nameof(WebGLAudioUnlocker));
        DontDestroyOnLoad(unlockerObject);
        unlockerObject.AddComponent<WebGLAudioUnlocker>();
    }

    [Preserve]
    public void UnlockAudio()
    {
        if (isUnlocked)
        {
            return;
        }

        AudioListener.pause = false;

        AudioSource source = gameObject.AddComponent<AudioSource>();
        source.playOnAwake = false;
        source.spatialBlend = 0f;
        source.volume = 0f;
        source.clip = AudioClip.Create("WebGLAudioUnlock", 1, 1, 44100, false);
        source.Play();

        isUnlocked = true;
    }
#endif
}
