using UnityEngine;
using Key = UnityEngine.InputSystem.Key;
namespace Gameframework
{
    public class DeviceOverlay : BaseBehaviour
    {
        #region public properties
        public GameObject IphoneXFrame = null;
        public GameObject SafeArea = null;
        #endregion

        private void Start()
        {
#if UNITY_EDITOR
            DontDestroyOnLoad(gameObject);
#else
            Destroy(gameObject);
#endif

        }
#if UNITY_EDITOR
        void Update()
        {
            if (GameInput.GetKeyUp(Key.X))
            {
                IphoneXFrame.SetActive(!IphoneXFrame.activeInHierarchy);
            }

            if (GameInput.GetKeyUp(Key.S))
            {
                SafeArea.SetActive(!SafeArea.activeInHierarchy);
            }

            if (GameInput.GetKeyUp(Key.R))
            {
                SafeArea.transform.SetParent(null);                     // remove safe area
                IphoneXFrame.transform.Rotate(0, 180, 0);               // rotate it 
                SafeArea.transform.SetParent(IphoneXFrame.transform);   // put the safe area back on
            }
        }
#endif
    }
}
