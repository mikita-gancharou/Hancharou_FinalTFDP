using UnityEngine;

namespace Racing.UI
{
    /// <summary>
    /// Shows the mouse cursor while a menu is on screen and hides it the rest of the time, so it
    /// never sits over the road while racing. A menu calls <see cref="Keep"/> every frame it is up.
    /// </summary>
    public sealed class MenuCursor : MonoBehaviour
    {
        static MenuCursor instance;
        static int keptFrame = -100;

        public static void Keep()
        {
            keptFrame = Time.frameCount;
            if (!UnityEngine.Cursor.visible)
                UnityEngine.Cursor.visible = true;
            if (instance == null)
            {
                var go = new GameObject("Menu Cursor");
                DontDestroyOnLoad(go);
                instance = go.AddComponent<MenuCursor>();
            }
        }

        void LateUpdate()
        {
            bool show = Time.frameCount - keptFrame <= 1;
            if (UnityEngine.Cursor.visible != show)
                UnityEngine.Cursor.visible = show;
        }
    }
}
