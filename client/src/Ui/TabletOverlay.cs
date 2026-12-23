using System;
using UnityEngine;

namespace FieldTablet
{
    /// <summary>
    /// Holds the OnGUI callback. Unity calls OnGUI several times per frame on every enabled behaviour that has one,
    /// so this component is only enabled while there is something to show (tablet open, world markers, messages).
    /// </summary>
    internal sealed class TabletOverlay : MonoBehaviour
    {
        public TabletOverlay(IntPtr pointer) : base(pointer) { }

        internal TabletController Tablet;

        private void Awake()
        {
            useGUILayout = false; // we never use GUILayout, so skip Unity's extra layout pass
            enabled = false;
        }

        private void OnGUI()
        {
            Tablet?.OnGui();
        }
    }
}
