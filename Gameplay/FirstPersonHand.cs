using System;
using Microsoft.Xna.Framework;
using MDSM.Core;
using MDSM.Inventories;
using MDSM.Rendering;

namespace MDSM.Gameplay;

// Presentation only: Minecraft Beta 1.7.3 equip transition (ItemRenderer.updateEquippedItem)
// and camera look-lag sway (EntityPlayerSP.renderArmPitch / renderArmYaw).
public sealed class FirstPersonHand
{
    // Beta 1.7.3 advances equippedProgress by 0.4 per 20 Hz tick = 8.0 / second,
    // swapping the displayed item once progress dips below 0.1.
    internal const float EquipRatePerSecond = 8.0f;
    internal const float SwapThreshold = 0.1f;
    internal const float EquipDropDistance = 0.6f;
    internal const float LookLagScale = 0.1f;
    internal const float MaximumLookLagRadians = 0.14f;

    private bool _equipInitialized;
    private int _displayedSlot;
    private ItemId _displayedItem;
    private bool _displayedEmpty = true;
    private float _equipProgress = 1f;
    private float _previousEquipProgress = 1f;

    private bool _lookInitialized;
    private float _armPitch;
    private float _previousArmPitch;
    private float _armYaw;
    private float _previousArmYaw;

    internal float CurrentEquipProgress => _equipProgress;

    public void Update(Inventory inventory, Camera camera, float elapsed)
    {
        if (!float.IsFinite(elapsed) || elapsed <= 0f) return;

        if (inventory != null)
        {
            ItemStack selected = inventory.Selected;
            int slot = inventory.SelectedSlot;
            if (!_equipInitialized)
            {
                _displayedSlot = slot;
                _displayedItem = selected.Item;
                _displayedEmpty = selected.IsEmpty;
                _equipProgress = 1f;
                _previousEquipProgress = 1f;
                _equipInitialized = true;
            }
            else
            {
                _previousEquipProgress = _equipProgress;
                bool sameDisplayed = slot == _displayedSlot
                    && selected.IsEmpty == _displayedEmpty
                    && (selected.IsEmpty || selected.Item == _displayedItem);
                float target = sameDisplayed ? 1f : 0f;
                float step = EquipRatePerSecond * elapsed;
                _equipProgress = Math.Clamp(_equipProgress + Math.Clamp(target - _equipProgress, -step, step), 0f, 1f);
                if (_equipProgress < SwapThreshold)
                {
                    _displayedSlot = slot;
                    _displayedItem = selected.Item;
                    _displayedEmpty = selected.IsEmpty;
                }
            }
        }

        if (camera != null)
        {
            if (!_lookInitialized)
            {
                _armPitch = _previousArmPitch = camera.Pitch;
                _armYaw = _previousArmYaw = camera.Yaw;
                _lookInitialized = true;
            }
            else
            {
                _previousArmPitch = _armPitch;
                _previousArmYaw = _armYaw;
                // Continuous equivalent of Beta 1.7.3's 0.5 damping per 1/20 s tick.
                float factor = 1f - MathF.Pow(0.5f, elapsed / 0.05f);
                _armPitch += (camera.Pitch - _armPitch) * factor;
                _armYaw = MathHelper.WrapAngle(_armYaw + MathHelper.WrapAngle(camera.Yaw - _armYaw) * factor);
            }
        }
    }

    public float EquipProgress(float interpolation)
        => MathHelper.Lerp(_previousEquipProgress, _equipProgress, Math.Clamp(interpolation, 0f, 1f));

    public Matrix EquipTransform(float interpolation)
    {
        float drop = -(1f - EquipProgress(interpolation)) * EquipDropDistance;
        return MathF.Abs(drop) < 1e-6f ? Matrix.Identity : Matrix.CreateTranslation(0f, drop, 0f);
    }

    public Matrix LookSway(Camera camera, float interpolation)
    {
        if (camera == null || !_lookInitialized) return Matrix.Identity;
        float alpha = Math.Clamp(interpolation, 0f, 1f);
        float interpPitch = MathHelper.Lerp(_previousArmPitch, _armPitch, alpha);
        float interpYaw = MathHelper.WrapAngle(_previousArmYaw + MathHelper.WrapAngle(_armYaw - _previousArmYaw) * alpha);
        // Camera.Pitch is positive looking up (opposite of Beta's rotationPitch), so negate for matching lag.
        float pitchLag = Math.Clamp(-(camera.Pitch - interpPitch) * LookLagScale, -MaximumLookLagRadians, MaximumLookLagRadians);
        float yawLag = Math.Clamp(MathHelper.WrapAngle(camera.Yaw - interpYaw) * LookLagScale, -MaximumLookLagRadians, MaximumLookLagRadians);
        if (MathF.Abs(pitchLag) < 1e-6f && MathF.Abs(yawLag) < 1e-6f) return Matrix.Identity;
        // OpenGL order: Rx(pitchLag) * Ry(yawLag) -> reversed for MonoGame row vectors.
        return Matrix.CreateRotationY(yawLag) * Matrix.CreateRotationX(pitchLag);
    }

    internal ViewModelSelection DisplayedSelection(GameState state, Inventory inventory)
    {
        if (state != GameState.Playing) return new(ViewModelKind.Hidden, default);
        if (!_equipInitialized) return ViewModelSelection.Select(state, inventory);
        return ViewModelSelection.SelectItem(state, _displayedEmpty, _displayedItem);
    }

    public void Reset()
    {
        _equipInitialized = false;
        _displayedSlot = 0;
        _displayedItem = default;
        _displayedEmpty = true;
        _equipProgress = 1f;
        _previousEquipProgress = 1f;
        _lookInitialized = false;
        _armPitch = _previousArmPitch = 0f;
        _armYaw = _previousArmYaw = 0f;
    }
}
