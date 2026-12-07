using UnityEngine;
namespace CargoSquad
{
    public static class ContextInteraction
    {
        public static string Prompt;
        private static int claimedFrame=-1;
        public static bool Claim(bool pressed)
        {
            if(!pressed || claimedFrame==Time.frameCount)return false;claimedFrame=Time.frameCount;return true;
        }
    }
}
