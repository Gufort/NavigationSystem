using UnityEngine;
using UnityEngine.SceneManagement;

namespace Navigation
{
    public sealed class SceneLink : MonoBehaviour
    {
        [SerializeField] private string sceneName;

        public void Open()
        {
            SceneManager.LoadScene(sceneName);
        }
    }
}
