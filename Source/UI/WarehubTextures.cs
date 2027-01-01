using UnityEngine;
using Verse;

namespace RimWarehub
{
    [StaticConstructorOnStartup]
    public static class WarehubTextures
    {
        public static readonly Texture2D OpenContents = Gizmo("Gizmo_OpenContents");
        public static readonly Texture2D OpenNetwork = Gizmo("Gizmo_OpenNetwork");
        public static readonly Texture2D Link = Gizmo("Gizmo_Link");
        public static readonly Texture2D Organize = Gizmo("Gizmo_Organize");
        public static readonly Texture2D TerminalToggle = Gizmo("Gizmo_TerminalToggle");

        private static Texture2D Gizmo(string name) => ContentFinder<Texture2D>.Get("RimWarehub/UI/Gizmos/" + name);
    }
}
