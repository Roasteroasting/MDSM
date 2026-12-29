using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Microsoft.Xna.Framework;
using MDSM.Networking;
using MDSM.Worlds;
using MDSM.Worlds.Streaming;

namespace MDSM.Persistence;

public sealed partial class GameSession
{
    private readonly List<ChunkAddress> _streamCenters = new();
    internal WorldPosition? PendingTeleport {get;private set;}
    private Point3? _pendingTeleporterPartner;
    private bool _pendingTeleportAllowFluid;
    internal string StreamingNotice {get;private set;}
    private int _reportedErrorVersion;
    internal bool ConsumeStreamingWarning(out string message)
    {
        message=null;
        var life=World.ChunkLifecycle;
        if(life==null||life.Error==null||life.ErrorVersion==_reportedErrorVersion)return false;
        _reportedErrorVersion=life.ErrorVersion;
        message="CHUNK LOAD/SAVE FAILED: "+life.Error.Message;
        return true;
    }
    internal bool RequestTeleport(WorldPosition target, bool allowFluid = false)
    {
        if(!World.IsInfinite||!target.Valid||target.Y<World.MinY||target.Y>(Player.Creative?World.MaxY-2:World.MaxY+16))return false;
        if(target.X< -Coordinates.MaximumBlock+Gameplay.Player.HalfWidth||target.Z< -Coordinates.MaximumBlock+Gameplay.Player.HalfWidth||target.X>Coordinates.MaximumBlock-Gameplay.Player.HalfWidth||target.Z>Coordinates.MaximumBlock-Gameplay.Player.HalfWidth)return false;
        World.ChunkLifecycle?.ClearTransientLoadErrors();
        Boats.DismountLocal(Player);
        PendingTeleport=target;_pendingTeleportAllowFluid=allowFluid;_pendingTeleporterPartner=null;Player.StopMovement();Mining.Reset();Bow.Cancel();Bobbing.Reset();Swing.Reset();Hand.Reset();return true;
    }
    internal bool RequestTeleporterArrival(WorldPosition target, Point3 partner)
    {
        if(!RequestTeleport(target, allowFluid: true))return false;
        _pendingTeleporterPartner=partner;
        return true;
    }
    internal bool AdvanceStreaming(out bool reframed, MultiplayerHost host = null)
    {
        reframed=false;if(!World.IsInfinite)return true;
        WorldPosition target=PendingTeleport??Player.AbsolutePosition;
        long ox=Coordinates.FloorDiv((long)Math.Floor(target.X),16)*16,oz=Coordinates.FloorDiv((long)Math.Floor(target.Z),16)*16;
        if(Math.Abs(target.X-World.OriginX)>64||Math.Abs(target.Z-World.OriginZ)>64)
        {
            Projectiles.PrepareReframe();
            Vector3 delta=new(World.OriginX-ox,0,World.OriginZ-oz);World.SetOrigin(ox,oz);Projectiles.FinishReframe();Hostiles.Reframe(delta);
            foreach(var mob in Mobs.Entities)mob.FrameChanged();World.Weather.Reframe(delta);World.Particles.Reframe(delta);Bobbing.Reframe(delta);Sleep.Reframe(delta);PlayerVisual.Reframe(delta);Sounds.Clear();
            Camera.Position=Player.EyePosition;reframed=true;
        }
        var center=ChunkAddress.At((long)Math.Floor(target.X),(long)Math.Floor(target.Z));
        var center3D=SectionCoord.At((long)Math.Floor(target.X),Math.Clamp((int)Math.Floor(target.Y),World.MinY,World.MaxY-1),(long)Math.Floor(target.Z));
        if(World.IsRemote)
        {
            if(!World.IsLoaded(new(center.BlockX,0,center.BlockZ))){Player.StopMovement();StreamingNotice="RECEIVING WORLD CHUNKS...";return false;}
            StreamingNotice=null;return true;
        }
        if(host!=null && host.IsRunning && host.PlayerCount>0)
        {
            host.FillChunkCenters(center,_streamCenters);
            World.UpdateStreamingCenters(CollectionsMarshal.AsSpan(_streamCenters));
        }
        else if(World.Config.CubicStreaming)
            World.UpdateSectionStreaming(center3D);
        else
            World.UpdateStreaming(center);
        if(PendingTeleport.HasValue)Camera.Position=World.LocalPosition(target)+Vector3.Up*Gameplay.Player.StandingEyeHeight;
        int checkY = (center3D.Y < 0 || center3D.Y >= 8) ? center3D.BlockY : 0;
        int floorBlockY = Math.Clamp((int)Math.Floor(target.Y) - 1, World.MinY, World.MaxY - 1);
        int floorSecY = (int)Coordinates.FloorDiv(floorBlockY, 16);
        bool checkFloorSec = PendingTeleport.HasValue && World.Config.CubicStreaming && floorSecY != center3D.Y;
        int headBlockY = Math.Clamp((int)Math.Floor(target.Y + Gameplay.Player.BodyHeight), World.MinY, World.MaxY - 1);
        int headSecY = (int)Coordinates.FloorDiv(headBlockY, 16);
        bool checkHeadSec = PendingTeleport.HasValue && World.Config.CubicStreaming && headSecY != center3D.Y && headSecY != floorSecY;
        bool centerFailed=World.ChunkLifecycle.HasFailed(center3D) || (checkFloorSec && World.ChunkLifecycle.HasFailed(new SectionCoord(center3D.X, floorSecY, center3D.Z))) || (checkHeadSec && World.ChunkLifecycle.HasFailed(new SectionCoord(center3D.X, headSecY, center3D.Z)));
        bool anyNeighborFailed=false;
        bool ready=true;
        for(int z=-1;z<=1;z++)for(int x=-1;x<=1;x++)
        {
            long bx=(center.X+x)*16,bz=(center.Z+z)*16;
            if(!Coordinates.Valid(bx,bz)||!Coordinates.Valid(bx+15,bz+15))continue;
            var cell3D=new SectionCoord(center3D.X+x,center3D.Y,center3D.Z+z);
            var floorCell3D=new SectionCoord(center3D.X+x,floorSecY,center3D.Z+z);
            var headCell3D=new SectionCoord(center3D.X+x,headSecY,center3D.Z+z);
            if(World.ChunkLifecycle.HasFailed(cell3D) || (checkFloorSec && World.ChunkLifecycle.HasFailed(floorCell3D)) || (checkHeadSec && World.ChunkLifecycle.HasFailed(headCell3D)))
            {
                anyNeighborFailed=true;
                if(x==0&&z==0)ready=false;
            }
            else if(!World.IsLoaded(new(bx,checkY,bz)) || (checkFloorSec && !World.IsLoaded(new(bx,floorBlockY,bz))) || (checkHeadSec && !World.IsLoaded(new(bx,headBlockY,bz))))ready=false;
        }
        bool centerLoaded=World.IsLoaded(new(center.BlockX,checkY,center.BlockZ)) && (!checkFloorSec || World.IsLoaded(new(center.BlockX,floorBlockY,center.BlockZ))) && (!checkHeadSec || World.IsLoaded(new(center.BlockX,headBlockY,center.BlockZ)));
        if(PendingTeleport.HasValue && ((centerFailed&&!centerLoaded) || (anyNeighborFailed&&!ready)))
        {
            PendingTeleport=null;_pendingTeleportAllowFluid=false;_pendingTeleporterPartner=null;
            StreamingNotice="TELEPORT CANCELLED - CHUNK FAILED TO LOAD"+(World.ChunkLifecycle.Error!=null?": "+World.ChunkLifecycle.Error.Message:".");
            return false;
        }
        if(!PendingTeleport.HasValue && centerFailed && !centerLoaded)
        {
            StreamingNotice="CHUNK LOAD/SAVE FAILED: "+(World.ChunkLifecycle.Error?.Message??"terrain unavailable");
            return false;
        }
        if(!ready){StreamingNotice="LOADING NEARBY TERRAIN...";return false;}
        if(PendingTeleport is WorldPosition destination)
        {
            Vector3 local=World.LocalPosition(destination);var bounds=new BoundingBox(local+new Vector3(-Gameplay.Player.HalfWidth,0,-Gameplay.Player.HalfWidth),local+new Vector3(Gameplay.Player.HalfWidth,Gameplay.Player.BodyHeight,Gameplay.Player.HalfWidth));
            bool allowFluid = _pendingTeleportAllowFluid;
            Point3? partner = _pendingTeleporterPartner;
            PendingTeleport=null;_pendingTeleportAllowFluid=false;_pendingTeleporterPartner=null;
            if(partner.HasValue && World.GetBlock(partner.Value.X,partner.Value.Y,partner.Value.Z)!=SubterraneanContent.TeleporterBlock)
            {StreamingNotice="TELEPORTER DESTINATION REMOVED.";return false;}
            if(World.IntersectsSolid(bounds)||(!allowFluid&&(Water.Intersects(World,bounds)||Lava.Intersects(World,bounds)||World.Fire.Contact(bounds))))
            {StreamingNotice="UNSAFE TELEPORT DESTINATION; POSITION RETAINED.";return false;}
            Player.SetAbsolute(destination);Player.StopMovement();Camera.Position=Player.EyePosition;
            if(partner.HasValue){Teleporters.ArmArrival(partner.Value);Sounds?.At(Audio.SoundKind.Click,Player.Position);}
        }
        StreamingNotice=null;return true;
    }
    private bool _streamClosed;
    internal void CloseStreaming(bool checkpointIsCurrent=false)
    {if(World.IsInfinite&&World.ChunkLifecycle!=null&&!_streamClosed){try{World.ChunkLifecycle.CloseAsync(checkpointIsCurrent).AsTask().GetAwaiter().GetResult();_streamClosed=true;World.Lighting.DisposeTowers();}catch(AggregateException e){throw new System.IO.IOException("Could not close all Infinite chunk records. The session remains open.",e);}}}
}
