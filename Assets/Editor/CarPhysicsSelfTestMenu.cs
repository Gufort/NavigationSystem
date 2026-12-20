#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;

namespace Navigation.Editor
{
    /// <summary>
    /// Пункт меню для запуска проверки физики машины в Play Mode.
    /// Сама проверка живёт в CarPhysicsSelfTest и запускается после загрузки сцены.
    /// </summary>
    public static class CarPhysicsSelfTestMenu
    {
        [MenuItem("Navigation/Проверить физику машины")]
        public static void Run()
        {
            if (EditorApplication.isPlaying)
            {
                Debug.LogWarning("Сначала выйдите из Play Mode, затем запустите проверку физики.");
                return;
            }

            SessionState.SetBool(CarPhysicsSelfTest.MenuRequestKey, true);
            EditorApplication.EnterPlaymode();
        }
    }
}
#endif
