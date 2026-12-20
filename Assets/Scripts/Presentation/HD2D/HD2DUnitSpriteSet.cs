using UnityEngine;

namespace FE.Presentation
{
    /// <summary>
    /// Authorable HD-2D 2-direction (Front/Back, horizontally flipped for 4-way illusion)
    /// unit sprite set. Also reserves an optional unarmed-body + weapon overlay slot so
    /// multi-weapon inventory swaps can reuse the same base animation frames.
    /// </summary>
    [CreateAssetMenu(
        fileName = "HD2DUnitSpriteSet",
        menuName = "FE/HD-2D/Unit Sprite Set")]
    public sealed class HD2DUnitSpriteSet : ScriptableObject
    {
        [Header("Front Frames (Facing Toward Camera)")]
        [SerializeField] private Texture2D[] frontIdleFrames;
        [SerializeField] private Texture2D[] frontWalkFrames;

        [Header("Back Frames (Facing Away From Camera)")]
        [SerializeField] private Texture2D[] backIdleFrames;
        [SerializeField] private Texture2D[] backWalkFrames;

        [Header("Optional Normal Maps (Aligned with Frames)")]
        [SerializeField] private Texture2D frontNormalMap;
        [SerializeField] private Texture2D backNormalMap;

        [Header("Optional Weapon Layer (Unarmed Base + Weapon Swap)")]
        [SerializeField] private Texture2D weaponOverlayTexture;
        [SerializeField] private Vector2 weaponSocketOffset = new Vector2(0.24f, 0.42f);

        [Header("World Dimensions & Playback")]
        [SerializeField, Min(0.1f)] private float spriteWidth = 1.08f;
        [SerializeField, Min(0.1f)] private float spriteHeight = 1.08f;
        [SerializeField, Min(0.5f)] private float idleFps = 5f;
        [SerializeField, Min(0.5f)] private float walkFps = 10f;

        public Texture2D[] FrontIdleFrames => frontIdleFrames;
        public Texture2D[] FrontWalkFrames => frontWalkFrames;
        public Texture2D[] BackIdleFrames => backIdleFrames;
        public Texture2D[] BackWalkFrames => backWalkFrames;
        public Texture2D FrontNormalMap => frontNormalMap;
        public Texture2D BackNormalMap => backNormalMap;
        public Texture2D WeaponOverlayTexture => weaponOverlayTexture;
        public Vector2 WeaponSocketOffset => weaponSocketOffset;
        public float SpriteWidth => spriteWidth;
        public float SpriteHeight => spriteHeight;
        public float IdleFps => idleFps;
        public float WalkFps => walkFps;

        public bool HasValidIdleFrames =>
            frontIdleFrames != null && frontIdleFrames.Length > 0;
    }
}
