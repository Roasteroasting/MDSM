using Microsoft.Xna.Framework;
using MDSM.Inventories;

namespace MDSM.Rendering;

internal readonly record struct PlayerVisualState(
    Vector3 Position,
    float BodyYaw,
    float HeadYaw,
    float HeadPitch,
    float WalkPhase,
    float WalkBlend,
    float SprintBlend,
    float AnimTime,
    float VerticalSpeed,
    float SwingProgress,
    bool Crouching,
    bool Grounded,
    bool Swimming,
    bool Flying,
    bool RidingBoat,
    bool Hurt,
    byte ColorIndex,
    ItemId HeldItem,
    ItemId Helmet = default,
    ItemId Chestplate = default,
    ItemId Leggings = default,
    ItemId Boots = default,
    ItemId Face = default);
