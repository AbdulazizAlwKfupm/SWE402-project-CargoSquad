using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
namespace CargoSquad.Player
{
    /// <summary>One device decision per Input System update, shared by prompts and gameplay. Ignore stick drift and cursor warps.</summary>
    public static class PlayerInputContext
    {
        public const float TriggerThreshold=.25f;
        private static int padId=-1;
        private static uint inputStep=uint.MaxValue;private static InputUpdateType updateType;
        private static bool gamepad,previousShoot,shootPressed;
        private static Vector2 lastMove,lastLook;
        private static float lastLeftTrigger,lastRightTrigger;
        public static Vector2 DeadZone(Vector2 value)
        {
            float magnitude=value.magnitude;if(magnitude<=.2f)return Vector2.zero;
            return value.normalized*Mathf.Clamp01((magnitude-.2f)/.75f);
        }
        static void Poll()
        {
            if(inputStep==InputState.updateCount && updateType==InputState.currentUpdateType && padId==(Gamepad.current!=null?Gamepad.current.deviceId:-1))return;
            inputStep=InputState.updateCount;updateType=InputState.currentUpdateType;
            var pad=Gamepad.current;
            if(pad==null){gamepad=false;padId=-1;previousShoot=false;shootPressed=false;return;}
            var move=pad.leftStick.ReadUnprocessedValue();var look=pad.rightStick.ReadUnprocessedValue();float left=pad.leftTrigger.ReadValue(),right=pad.rightTrigger.ReadValue();
            if(padId!=pad.deviceId){padId=pad.deviceId;lastMove=lastLook=Vector2.zero;lastLeftTrigger=lastRightTrigger=0;previousShoot=false;}
            bool active=((move-lastMove).sqrMagnitude>.004f && move.magnitude>.2f) || ((look-lastLook).sqrMagnitude>.004f && look.magnitude>.2f) || Mathf.Abs(left-lastLeftTrigger)>.05f || Mathf.Abs(right-lastRightTrigger)>.05f ||
                pad.buttonNorth.wasPressedThisFrame || pad.buttonSouth.wasPressedThisFrame || pad.buttonWest.wasPressedThisFrame || pad.buttonEast.wasPressedThisFrame || pad.startButton.wasPressedThisFrame || pad.dpad.up.wasPressedThisFrame || pad.dpad.down.wasPressedThisFrame || pad.dpad.left.wasPressedThisFrame || pad.dpad.right.wasPressedThisFrame || pad.rightShoulder.wasPressedThisFrame || pad.leftShoulder.wasPressedThisFrame;
            if(active)gamepad=true;
            var mouse=Mouse.current;
            if((Keyboard.current!=null && Keyboard.current.anyKey.wasPressedThisFrame) || (mouse!=null && (mouse.leftButton.wasPressedThisFrame || mouse.rightButton.wasPressedThisFrame || (!gamepad && mouse.delta.ReadValue().sqrMagnitude>4))))gamepad=false;
            bool held=right>=TriggerThreshold;shootPressed=held && !previousShoot;previousShoot=held;
            if(active || gamepad){lastMove=move;lastLook=look;lastLeftTrigger=left;lastRightTrigger=right;}
        }
        public static bool GamepadInUse {get{Poll();return gamepad && Gamepad.current!=null;}}
        public static Vector2 Move {get{Poll();return Gamepad.current!=null?DeadZone(Gamepad.current.leftStick.ReadUnprocessedValue()):Vector2.zero;}}
        public static Vector2 Look {get{Poll();return Gamepad.current!=null?DeadZone(Gamepad.current.rightStick.ReadUnprocessedValue()):Vector2.zero;}}
        public static bool ShootHeld=>Gamepad.current!=null && Gamepad.current.rightTrigger.ReadValue()>=TriggerThreshold;
        public static bool ShootPressed {get{Poll();return shootPressed;}}
        public static bool InteractPressed=>(Keyboard.current!=null && Keyboard.current.eKey.wasPressedThisFrame) || (Gamepad.current!=null && Gamepad.current.buttonWest.wasPressedThisFrame);
        public static string InteractHint=>GamepadInUse?"<sprite name=\"Square\">":"[E]";
        public static string AbilityHint=>GamepadInUse?"<sprite name=\"L1\">":"[Q]";
        public static string MenuHint=>GamepadInUse?"<sprite name=\"Cross\"> Confirm   <sprite name=\"Circle\"> Back":"Click: confirm   Esc: back";
    }
}
