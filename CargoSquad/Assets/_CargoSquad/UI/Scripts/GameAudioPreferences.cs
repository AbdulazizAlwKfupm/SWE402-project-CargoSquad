using UnityEngine;
namespace CargoSquad.UI
{
    public static class GameAudioPreferences
    {
        public static string PreferenceKeyOverride;
        static string Key=>PreferenceKeyOverride??"CargoSquad.MasterVolume";
        public static float Volume=>AudioListener.volume;
        public static void ApplySaved()=>AudioListener.volume=Mathf.Clamp01(PlayerPrefs.GetFloat(Key,.8f));
        public static void SetVolume(float value){AudioListener.volume=Mathf.Clamp01(value);PlayerPrefs.SetFloat(Key,AudioListener.volume);}
        public static void Save()=>PlayerPrefs.Save();
    }
}
