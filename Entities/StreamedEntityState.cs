using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using MDSM.Worlds;
using MDSM.Worlds.Streaming;

namespace MDSM.Entities;

public sealed partial class PassiveMobPopulation
{
    internal LocatedMob[] CaptureChunk(ChunkAddress a)
    {
        if (_mobs.Count == 0) return Array.Empty<LocatedMob>();
        List<LocatedMob> list = null;
        for (int i = 0; i < _mobs.Count; i++)
        {
            var m = _mobs[i];
            if (!ChunkGameplay.Owns(a, m.AbsolutePosition)) continue;
            (list ??= new()).Add(new LocatedMob(m.CaptureState() with { Position = Vector3.Zero }, m.AbsolutePosition));
        }
        return list == null ? Array.Empty<LocatedMob>() : list.ToArray();
    }
    internal MobRespawnState[] CapturePending(ChunkAddress a)
    {
        if (_pending.Count == 0) return Array.Empty<MobRespawnState>();
        List<MobRespawnState> list = null;
        for (int i = 0; i < _pending.Count; i++)
        {
            var p = _pending[i];
            if (p.Home.HasValue && ChunkGameplay.Owns(a, p.Home.Value))
                (list ??= new()).Add(p);
        }
        return list == null ? Array.Empty<MobRespawnState>() : list.ToArray();
    }
    internal void AttachChunk(LocatedMob[] states,MobRespawnState[] pending)
    {
        foreach(var s in states)
        {
            using var _ = _world.TemporaryOrigin(s.Position);
            AddSaved(s.State with{Position=_world.LocalPosition(s.Position)});
            _mobs[^1].SetAbsolute(s.Position);
            if(!s.State.Bred)_targets[(int)s.State.Species]++;
        }
        foreach(var p in pending){if(!p.Home.HasValue||!double.IsFinite(p.RemainingSeconds)||p.RemainingSeconds<0||p.RemainingSeconds>MaximumRespawnSeconds||!MobDefinitions.IsPassive(p.Species))throw new System.IO.InvalidDataException("Invalid streamed respawn.");_pending.Add(p);_targets[(int)p.Species]++;}
    }
    internal void DetachChunk(ChunkAddress a)
    {
        bool removed = false;
        for(int i=_mobs.Count-1;i>=0;i--){var m=_mobs[i];if(!ChunkGameplay.Owns(a,m.AbsolutePosition))continue;if(!m.Bred){_living[(int)m.Species]--;_targets[(int)m.Species]--;}_ids.Remove(m.Id);if(m.NetworkId!=0)_byNetworkId.Remove(m.NetworkId);_mobs.RemoveAt(i);removed=true;}
        for(int i=_pending.Count-1;i>=0;i--)if(_pending[i].Home is Point3 p&&ChunkGameplay.Owns(a,p)){_targets[(int)_pending[i].Species]--;_pending.RemoveAt(i);}
        if(removed)_breedingCells.Clear();
    }
}
public sealed partial class HostilePopulation
{
    internal LocatedMob[] CaptureChunk(ChunkAddress a)
    {
        if (_mobs.Count == 0) return Array.Empty<LocatedMob>();
        List<LocatedMob> list = null;
        for (int i = 0; i < _mobs.Count; i++)
        {
            var m = _mobs[i];
            if (!ChunkGameplay.Owns(a, m.AbsolutePosition)) continue;
            (list ??= new()).Add(new LocatedMob(m.CaptureState() with { Position = Vector3.Zero }, m.AbsolutePosition));
        }
        return list == null ? Array.Empty<LocatedMob>() : list.ToArray();
    }
    internal void AttachChunk(LocatedMob[] states)
    {
        foreach(var s in states)
        {
            using var _ = _world.TemporaryOrigin(s.Position);
            var state=s.State with{Position=_world.LocalPosition(s.Position)};
            Validate(state,_world);
            if(_world.Time.SunlightLevel>0)
            {
                Point3 cell=World.GlobalCell(s.Position);
                if(!HasTrueRoofAbove(_world,cell.X,cell.Y+1,cell.Z))continue;
            }
            Add(state);
            _mobs[^1].SetAbsolute(s.Position);
        }
    }
    internal void DetachChunk(ChunkAddress a)
    {for(int i=_mobs.Count-1;i>=0;i--)if(ChunkGameplay.Owns(a,_mobs[i].AbsolutePosition)){var m=_mobs[i];_brains.Remove(m);if(m.NetworkId!=0)_byNetworkId.Remove(m.NetworkId);_mobs.RemoveAt(i);}}
    internal void Reframe(Vector3 delta)
    {foreach(var m in _mobs)m.FrameChanged();}
}
public sealed partial class DroppedItems
{
    internal LocatedDrop[] CaptureChunk(ChunkAddress a)
    {
        if (_items.Count == 0) return Array.Empty<LocatedDrop>();
        List<LocatedDrop> list = null;
        for (int i = 0; i < _items.Count; i++)
        {
            var item = _items[i];
            if (!ChunkGameplay.Owns(a, item.AbsolutePosition)) continue;
            (list ??= new()).Add(new LocatedDrop(item.Capture() with { Position = Vector3.Zero }, item.AbsolutePosition));
        }
        return list == null ? Array.Empty<LocatedDrop>() : list.ToArray();
    }
    internal void AttachChunk(LocatedDrop[] states)
    {
        foreach(var s in states)
        {
            using var _ = _world.TemporaryOrigin(s.Position);
            var state=s.State with{Position=_world.LocalPosition(s.Position)};
            Validate(state,_world.Size);
            if(!CanSpawn())throw new System.IO.InvalidDataException("Too many restored items.");
            var entity=Make(state);
            entity.SetAbsolute(s.Position);
            _items.Add(entity);
        }
    }
    internal void DetachChunk(ChunkAddress a)
    {
        if (_items.Count == 0) return;
        bool removed = false;
        for (int i = _items.Count - 1; i >= 0; i--)
            if (ChunkGameplay.Owns(a, _items[i].AbsolutePosition)) { _items.RemoveAt(i); removed = true; }
        if (removed) _mergeHeads.Clear();
    }
}
public sealed partial class Projectiles
{
    internal LocatedArrow[] CaptureChunk(ChunkAddress a)
    {
        if (_arrows.Count == 0) return Array.Empty<LocatedArrow>();
        List<LocatedArrow> list = null;
        for (int i = 0; i < _arrows.Count; i++)
        {
            var p = _arrows[i];
            var global = p.Global ?? _world.AbsolutePosition(p.Position);
            if (!ChunkGameplay.Owns(a, global)) continue;
            (list ??= new()).Add(new LocatedArrow(p with { Position = Vector3.Zero, Global = null }, global));
        }
        return list == null ? Array.Empty<LocatedArrow>() : list.ToArray();
    }
    internal void AttachChunk(LocatedArrow[] states)
    {foreach(var s in states){if(!float.IsFinite(s.State.Velocity.LengthSquared())||!float.IsFinite(s.State.Age)||s.State.Age<0)throw new System.IO.InvalidDataException("Invalid streamed projectile.");_arrows.Add(s.State with{Position=_world.LocalPosition(s.Position),Global=s.Position});}}
    internal void DetachChunk(ChunkAddress a)
    {
        for (int i = _arrows.Count - 1; i >= 0; i--)
        {
            var p = _arrows[i];
            if (ChunkGameplay.Owns(a, p.Global ?? _world.AbsolutePosition(p.Position)))
            {
                _arrows.RemoveAt(i);
                if (i < _networkIds.Count) _networkIds.RemoveAt(i);
            }
        }
    }
    internal void PrepareReframe(){for(int i=0;i<_arrows.Count;i++)_arrows[i]=_arrows[i] with{Global=_arrows[i].Global??_world.AbsolutePosition(_arrows[i].Position)};}
    internal void FinishReframe(){for(int i=0;i<_arrows.Count;i++)_arrows[i]=_arrows[i] with{Position=_world.LocalPosition(_arrows[i].Global.Value)};}
}
