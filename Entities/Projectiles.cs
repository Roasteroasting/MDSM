using System;
using System.Collections.Generic;
using System.IO;
using Microsoft.Xna.Framework;
using MDSM.Gameplay;
using MDSM.Inventories;
using MDSM.Worlds;
using MDSM.Audio;

namespace MDSM.Entities;

public enum ProjectileKind:byte { Arrow, Snowball }
public readonly record struct ArrowState(Vector3 Position,Vector3 Velocity,float Age,int Damage,Guid Bow,bool Hostile=false,ProjectileKind Kind=ProjectileKind.Arrow)
{
    internal MDSM.Worlds.Streaming.WorldPosition? Global {get;init;}
    internal Player Owner {get;init;}
    internal bool Collectible {get;init;}
}
public sealed partial class Projectiles
{
    public const int Maximum=256;
    public const float Lifetime=12,Gravity=18;
    public const float MaximumAltitude=1_000_000f;
    internal Random DropRandom {get;set;}=Random.Shared;
    private readonly World _world;
    private readonly List<ArrowState> _arrows=new();
    private readonly List<uint> _networkIds=new();
    public IReadOnlyList<ArrowState> Arrows=>_arrows;
    internal uint GetNetworkId(int index) => index < _networkIds.Count ? _networkIds[index] : 0;
    internal void SetNetworkId(int index, uint id)
    {
        while (_networkIds.Count < _arrows.Count) _networkIds.Add(0);
        if ((uint)index < (uint)_networkIds.Count) _networkIds[index] = id;
    }
    internal void UpsertRemote(uint networkId, ProjectileKind kind, MDSM.Worlds.Streaming.WorldPosition position, Vector3 velocity, bool hostile)
    {
        while (_networkIds.Count < _arrows.Count) _networkIds.Add(0);
        Vector3 local = _world.LocalPosition(position);
        for (int i = 0; i < _arrows.Count; i++)
        {
            if (_networkIds[i] == networkId)
            {
                _arrows[i] = _arrows[i] with { Position = local, Velocity = velocity, Global = _world.IsInfinite ? position : null };
                return;
            }
        }
        if (_arrows.Count >= Maximum) return;
        _arrows.Add(new ArrowState(local, velocity, 0, kind == ProjectileKind.Arrow ? 2 : 0, Guid.NewGuid(), hostile, kind) { Global = _world.IsInfinite ? position : null });
        _networkIds.Add(networkId);
    }
    internal bool RemoveRemote(uint networkId)
    {
        while (_networkIds.Count < _arrows.Count) _networkIds.Add(0);
        for (int i = 0; i < _arrows.Count; i++)
            if (_networkIds[i] == networkId)
            {
                _arrows[i] = _arrows[^1]; _arrows.RemoveAt(_arrows.Count - 1);
                _networkIds[i] = _networkIds[^1]; _networkIds.RemoveAt(_networkIds.Count - 1);
                return true;
            }
        return false;
    }
    internal int RemoveAll(ProjectileKind? kind=null)
    {
        if(!kind.HasValue){int count=_arrows.Count;_arrows.Clear();_networkIds.Clear();return count;}
        int removed=0;for(int i=_arrows.Count-1;i>=0;i--)if(_arrows[i].Kind==kind.Value){_arrows.RemoveAt(i);if(i<_networkIds.Count)_networkIds.RemoveAt(i);removed++;}return removed;
    }
    internal SoundEvents Sounds=>_world.Sounds;
    public Projectiles(World world,ArrowState[] states=null,ArrowState[] snowballs=null)
    {
        if((states?.Length??0)+(snowballs?.Length??0)>Maximum)throw new InvalidDataException("Too many projectiles.");
        _world=world;if(snowballs!=null)foreach(var snowball in snowballs){Validate(snowball,world);_arrows.Add(snowball);}
        if(states==null)return;
        foreach(var state in states){Validate(state,world);_arrows.Add(state);}
    }
    public bool ThrowSnowball(Inventory inventory,Vector3 origin,Vector3 direction,bool creative=false,Player owner=null)
    {
        if(inventory.Selected.Item!=Items.Snowball || _arrows.Count>=Maximum || !float.IsFinite(origin.LengthSquared()) || !float.IsFinite(direction.LengthSquared()) || direction.LengthSquared()<.001f
            || origin.X<_world.LocalMinX || origin.X>=_world.LocalMaxX || origin.Z<_world.LocalMinZ || origin.Z>=_world.LocalMaxZ || origin.Y<_world.MinY || origin.Y>MaximumAltitude)return false;
        var ball=new ArrowState(origin,Vector3.Normalize(direction)*18,0,0,Guid.NewGuid(),Kind:ProjectileKind.Snowball){Global=_world.IsInfinite?_world.AbsolutePosition(origin):null,Owner=owner};
        Validate(ball,_world);_arrows.Add(ball);if(!creative)inventory.ConsumeSelected();return true;
    }
    public bool Shoot(Inventory inventory,Vector3 origin,Vector3 direction,float power,Guid bow,bool creative=false,Player owner=null)
    {
        if(_arrows.Count>=Maximum || bow==Guid.Empty || inventory.Selected.Item!=Items.Bow || inventory.Selected.InstanceId!=bow
            || !float.IsFinite(power) || power<=0 || !float.IsFinite(direction.LengthSquared()) || !float.IsFinite(origin.LengthSquared())
            || direction.LengthSquared()<.00001f || origin.X<_world.LocalMinX || origin.X>=_world.LocalMaxX || origin.Z<_world.LocalMinZ || origin.Z>=_world.LocalMaxZ || origin.Y<_world.MinY || origin.Y>MaximumAltitude)return false;
        if(!creative && !inventory.Consume(Items.Arrow))return false;
        direction.Normalize();power=Math.Clamp(power,0,1);
        _arrows.Add(new ArrowState(origin,direction*(12+18*power),0,2+(int)MathF.Round(power*5),creative?Guid.NewGuid():bow){Global=_world.IsInfinite?_world.AbsolutePosition(origin):null,Owner=owner,Collectible=!creative});Sounds?.At(SoundKind.BowShoot,origin);return true;
    }
    public bool ShootHostile(Vector3 origin,Vector3 velocity)
    {if(_arrows.Count>=Maximum)return false;var arrow=new ArrowState(origin,velocity,0,2,Guid.NewGuid(),true){Global=_world.IsInfinite?_world.AbsolutePosition(origin):null};Validate(arrow,_world);_arrows.Add(arrow);Sounds?.At(SoundKind.BowShoot,origin);return true;}
    internal void RestoreHostileFlag(int index){if(index<0||index>=_arrows.Count)throw new InvalidDataException("Invalid arrow flag.");_arrows[index]=_arrows[index] with {Hostile=true};}
    public void Update(float elapsed,PassiveMobPopulation mobs,DroppedItems drops,Action<Guid> wear,HostilePopulation hostiles=null,Player player=null,IReadOnlyList<Player> extraPlayers=null,bool pvpEnabled=true,Action<Player,ProjectileKind> onPlayerHit=null)
    {
        if(!float.IsFinite(elapsed) || elapsed<=0)return;
        for(int i=_arrows.Count-1;i>=0;i--)
        {
            ArrowState arrow=_arrows[i];float remaining=elapsed;bool removed=false;
            var abs = arrow.Global ?? _world.AbsolutePosition(arrow.Position);
            if(!_world.IsSimulated(World.GlobalCell(abs)))continue;
            using var originScope = _world.TemporaryOrigin(abs);
            if (_world.IsInfinite) arrow = arrow with { Position = _world.LocalPosition(abs), Global = abs };
            while(remaining>1e-7 && !removed)
            {
                float dt=Math.Min(remaining,.025f);remaining-=dt;
                Vector3 delta=arrow.Velocity*dt-Vector3.Up*(.5f*Gravity*dt*dt),next=arrow.Position+delta;
                float length=delta.Length();float limit=BlockRaycaster.Cast(_world,arrow.Position,delta,length,solidOnly:true)?.Distance??length+.001f;
                PassiveMob target=null;var ray=new Ray(arrow.Position,delta/Math.Max(length,.000001f));
                for(int mobIndex=0;!arrow.Hostile && mobIndex<mobs.Entities.Count;mobIndex++)
                {
                    var mob=mobs.Entities[mobIndex];
                    float pad=length+mob.EffectiveHalfWidth+mob.EffectiveHeight+1f;
                    if(Vector3.DistanceSquared(mob.Position,arrow.Position)>pad*pad)continue;
                    float? hit=ray.Intersects(mob.Bounds);if(hit.HasValue && hit.Value<limit && hit.Value<=length && !mob.IsDead){limit=hit.Value;target=mob;}
                }
                if(!arrow.Hostile && hostiles!=null)for(int j=0;j<hostiles.Entities.Count;j++)
                {
                    PassiveMob mob=hostiles.Entities[j];
                    if(mob.IsDead)continue;
                    float pad=length+mob.EffectiveHalfWidth+mob.EffectiveHeight+1f;
                    if(Vector3.DistanceSquared(mob.Position,arrow.Position)>pad*pad)continue;
                    float? hit=ray.Intersects(mob.Bounds);if(hit.HasValue && hit.Value<limit && hit.Value<=length){limit=hit.Value;target=mob;}
                }
                Player hitPlayer=null;float? playerHit=null;
                bool canHitPlayers = arrow.Hostile || (pvpEnabled && arrow.Owner != null);
                if(canHitPlayers)
                {
                    if(player!=null && !player.IsDead && !ReferenceEquals(player,arrow.Owner) && (arrow.Hostile || !player.Creative))
                    {
                        float? h=ray.Intersects(player.Bounds);
                        if(h.HasValue && h.Value<limit && h.Value<=length){limit=h.Value;playerHit=h;hitPlayer=player;target=null;}
                    }
                    if(extraPlayers!=null)
                        for(int p=0;p<extraPlayers.Count;p++)
                        {
                            Player ep=extraPlayers[p];
                            if(ep==null || ep.IsDead || ReferenceEquals(ep,arrow.Owner) || (!arrow.Hostile && ep.Creative))continue;
                            float? h=ray.Intersects(ep.Bounds);
                            if(h.HasValue && h.Value<limit && h.Value<=length){limit=h.Value;playerHit=h;hitPlayer=ep;target=null;}
                        }
                }
                if(hitPlayer!=null)
                {
                    if(arrow.Kind==ProjectileKind.Snowball)
                    {
                        if(hitPlayer.ApplyKnockbackHit(_world,arrow.Velocity,0.5))
                            onPlayerHit?.Invoke(hitPlayer,arrow.Kind);
                    }
                    else
                    {
                        if(hitPlayer.TakeDamage(arrow.Damage,invulnerability:true,invulnerabilitySeconds:0.5))
                        {
                            hitPlayer.ApplyProjectileKnockback(_world,arrow.Velocity);
                            if(!arrow.Hostile)wear?.Invoke(arrow.Bow);
                            onPlayerHit?.Invoke(hitPlayer,arrow.Kind);
                        }
                    }
                    removed=true;
                }
                else if(target!=null)
                {
                    if(arrow.Kind==ProjectileKind.Snowball)target.Knockback(arrow.Position-arrow.Velocity);
                    else if(MobDefinitions.IsHostile(target.Species)?hostiles.Hit(target,arrow.Damage,arrow.Position-arrow.Velocity,drops):mobs.Hit(target,arrow.Damage,arrow.Position-arrow.Velocity,drops))wear?.Invoke(arrow.Bow);
                    removed=true;
                }
                else if(limit<=length)
                {
                    if(arrow.Kind==ProjectileKind.Arrow && !arrow.Hostile && arrow.Collectible && drops!=null && DropRandom.Next(3)==0)
                    {
                        Vector3 dropAt=arrow.Position+ray.Direction*MathF.Max(0,limit-0.1f);
                        drops.TrySpawn(new(Items.Arrow,1),dropAt,0.25f);
                    }
                    removed=true;
                }
                else if(arrow.Age+dt>=Lifetime || next.X<_world.LocalMinX || next.X>=_world.LocalMaxX || next.Z<_world.LocalMinZ || next.Z>=_world.LocalMaxZ || next.Y<_world.MinY || next.Y>MaximumAltitude)removed=true;
                if(removed && (target!=null || playerHit.HasValue && playerHit.Value<=length || limit<=length))Sounds?.At(SoundKind.ArrowHit,arrow.Position+ray.Direction*Math.Min(length,limit));
                arrow=arrow with {Global=_world.IsInfinite?_world.AbsolutePosition(next):null,Position=next,Velocity=arrow.Velocity-Vector3.Up*Gravity*dt,Age=arrow.Age+dt};
            }
            originScope.Dispose();
            if(removed){while(_networkIds.Count<_arrows.Count)_networkIds.Add(0);_arrows[i]=_arrows[^1];_arrows.RemoveAt(_arrows.Count-1);_networkIds[i]=_networkIds[^1];_networkIds.RemoveAt(_networkIds.Count-1);}
            else _arrows[i]=_world.IsInfinite && arrow.Global.HasValue ? arrow with { Position = _world.LocalPosition(arrow.Global.Value) } : arrow;
        }
    }
    public ArrowState[] Capture()=>CaptureKind(ProjectileKind.Arrow);
    public ArrowState[] CaptureSnowballs()=>CaptureKind(ProjectileKind.Snowball);
    private ArrowState[] CaptureKind(ProjectileKind kind)
    {int count=0;foreach(var arrow in _arrows)if(arrow.Kind==kind)count++;var result=new ArrowState[count];int index=0;foreach(var arrow in _arrows)if(arrow.Kind==kind)result[index++]=arrow;return result;}
    public static void Validate(ArrowState state,World world)
    {
        Vector3 p=state.Position,v=state.Velocity;
        if(!float.IsFinite(p.LengthSquared()) || !float.IsFinite(v.LengthSquared()) || p.X<world.LocalMinX || p.X>=world.LocalMaxX || p.Z<world.LocalMinZ || p.Z>=world.LocalMaxZ
            || p.Y<world.MinY || p.Y>MaximumAltitude || v.LengthSquared()>100000 || !float.IsFinite(state.Age) || state.Age<0 || state.Age>=Lifetime
            || (state.Kind==ProjectileKind.Arrow?state.Damage<1 || state.Damage>7:state.Kind!=ProjectileKind.Snowball || state.Damage!=0 || state.Hostile) || state.Bow==Guid.Empty)throw new InvalidDataException("Invalid projectile state.");
    }
}

public sealed class BowController
{
    private Guid _bow;
    public float DrawSeconds { get; private set; }
    public float Power=>Math.Clamp(DrawSeconds,0,1);
    public void Cancel(){_bow=Guid.Empty;DrawSeconds=0;}
    public bool Update(Inventory inventory,Projectiles projectiles,Vector3 origin,Vector3 direction,bool right,float elapsed,bool creative=false,Player owner=null)
    {
        if(inventory.Selected.Item!=Items.Bow || !float.IsFinite(elapsed) || elapsed<0){Cancel();return false;}
        bool ammunition=creative;
        for(int i=0;!ammunition && i<Inventory.SlotCount;i++)if(inventory[i].Item==Items.Arrow && !inventory[i].IsEmpty){ammunition=true;break;}
        if(!ammunition){Cancel();return false;}
        if(_bow!=Guid.Empty && _bow!=inventory.Selected.InstanceId)Cancel();
        if(right){if(_bow==Guid.Empty)projectiles.Sounds?.At(SoundKind.BowDraw,origin);_bow=inventory.Selected.InstanceId;DrawSeconds=Math.Min(1,DrawSeconds+elapsed);return false;}
        bool shot=_bow!=Guid.Empty && DrawSeconds>=.1f && projectiles.Shoot(inventory,origin,direction,Power,_bow,creative,owner);
        Cancel();return shot;
    }
}
