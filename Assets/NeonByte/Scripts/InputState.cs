using UnityEngine;

namespace NeonByte
{
    /// <summary>One frame of player input, already mapped to game actions. Mouse coordinates are canvas pixels.</summary>
    public struct InputState
    {
        public bool Up, Down, Left, Right;     // menu navigation (includes key repeat)
        public bool Confirm, Back, Pause, Any;
        public bool ToggleFullscreen;
        public Vector2 Mouse;
        public bool MouseValid, MouseMoved, Click;

        // Gameplay direction presses, in order, this frame (no repeat).
        public int DirCount;
        public Dir Dir0, Dir1, Dir2, Dir3;

        public void AddDir(Dir d)
        {
            switch (DirCount)
            {
                case 0: Dir0 = d; break;
                case 1: Dir1 = d; break;
                case 2: Dir2 = d; break;
                case 3: Dir3 = d; break;
                default: return;
            }
            DirCount++;
        }

        public Dir GetDir(int i)
        {
            switch (i)
            {
                case 0: return Dir0;
                case 1: return Dir1;
                case 2: return Dir2;
                default: return Dir3;
            }
        }

        public static InputState None { get { return new InputState(); } }
    }
}
