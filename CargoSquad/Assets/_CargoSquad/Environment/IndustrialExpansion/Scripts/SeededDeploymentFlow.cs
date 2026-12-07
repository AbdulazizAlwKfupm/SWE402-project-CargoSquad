using System.Collections;
using CargoSquad.Missions;
using CargoSquad.UI;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace CargoSquad.Maps
{
    /// <summary>Seeded-mission restart transport. CargoExtraction and the existing report remain authoritative.</summary>
    [DefaultExecutionOrder(-400), DisallowMultipleComponent]
    public sealed class SeededDeploymentFlow : MonoBehaviour
    {
        [SerializeField] CargoExtraction mission;
        [SerializeField] MissionResultPanel panel;
        bool bound, reloading;
        public int AcceptedRestartRequests { get; private set; }
        void Start()
        {
            if (bound || !panel || !panel.RestartButton) return;
            // Replace only this scene's runtime transport callback. No result UI, outcome or other scene is changed.
            panel.RestartButton.onClick.RemoveListener(panel.RestartMission);
            panel.RestartButton.onClick.AddListener(RequestFromButton);
            bound = true;
        }
        void RequestFromButton() => RequestRedeployment();
        public bool RequestRedeployment()
        {
            if (reloading || !mission || mission.Result.Outcome == MissionOutcome.None || !panel || !panel.Visible) return false;
            reloading = true; AcceptedRestartRequests++;
            panel.RestartButton.interactable = false;
            StartCoroutine(ReloadNextFrame());
            return true;
        }
        IEnumerator ReloadNextFrame()
        {
            Time.timeScale = 1;
            yield return null; // Coalesces repeated clicks before unloading the old scene.
            string path = gameObject.scene.path;
            if (Application.CanStreamedLevelBeLoaded(path)) SceneManager.LoadSceneAsync(path, LoadSceneMode.Single);
#if UNITY_EDITOR
            else UnityEditor.SceneManagement.EditorSceneManager.LoadSceneInPlayMode(path, new LoadSceneParameters(LoadSceneMode.Single));
#else
            else Debug.LogError("The seeded mission scene must be included in the build scene list before restart is available.", this);
#endif
        }
        void OnDestroy()
        {
            if (bound && panel && panel.RestartButton) panel.RestartButton.onClick.RemoveListener(RequestFromButton);
        }
#if UNITY_EDITOR
        public void Configure(CargoExtraction existingMission, MissionResultPanel existingPanel) { mission = existingMission; panel = existingPanel; }
#endif
    }
}
