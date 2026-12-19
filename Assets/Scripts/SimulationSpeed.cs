using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Navigation
{
    public sealed class SimulationSpeed : MonoBehaviour
    {
        [System.Serializable]
        private class Option
        {
            public Button button;
            public TMP_Text label;
            [Min(0f)] public float scale;
        }

        [SerializeField] private Option[] options;

        private static readonly Color32 ActiveColor = new Color32(22, 87, 181, 255);
        private static readonly Color32 InactiveColor = new Color32(229, 239, 255, 255);

        private void Awake()
        {
            foreach (Option option in options)
                option.button.onClick.AddListener(() => SelectSpeed(option.scale));
        }

        private void OnEnable()
        {
            SelectSpeed(1f);
        }

        private void SelectSpeed(float scale)
        {
            Time.timeScale = scale;

            foreach (Option option in options)
            {
                bool selected = option.scale == scale;
                option.button.image.color = selected ? ActiveColor : InactiveColor;
                option.label.color = selected ? Color.white : (Color)ActiveColor;
            }
        }

        private void OnDisable()
        {
            Time.timeScale = 1f;
        }
    }
}
