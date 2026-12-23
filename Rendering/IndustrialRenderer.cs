using System;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using MDSM.Gameplay;
using MDSM.Worlds;
namespace MDSM.Rendering;
public sealed partial class WorldRenderer
{
    private void DrawIndustrial(Camera camera)
    {
        bool applied = false;
        foreach(var s in _world.Industry.Entries){
            var center=_world.Center(s.Cell);
            if(s.Block==IndustrialContent.Axle&&s.Complete&&_frustum.Intersects(new BoundingSphere(center,2))){
                _industrialBuilder.Clear();
                double angle=s.Rotation+(s.Running?Math.Clamp(_world.Weather.MotionSeconds-s.LastMotion,0,ElectricalBalance.UpdateSeconds)*.8:0);
                _industrialBuilder.AppendWheel(angle,s.East);
                DrawModel(center,_world.Lighting.PackedForRendering(center));
            }
            if(s.Block==IndustrialContent.TowerBase&&s.Complete&&s.Watts>=IndustrialBalance.Positive(IndustrialBalance.TowerWatts,3000)*.99){
                var lamp=_world.LocalPosition(s.Lamp);
                if(!_frustum.Intersects(new BoundingSphere(lamp,1)))continue;
                _industrialBuilder.Clear();_industrialBuilder.AppendIndustrial(IndustrialContent.ArcLamp,new(-.002f),scale:1.004f);
                DrawModel(lamp,14);
            }
        }
        void DrawModel(Vector3 at,byte packed){
            if (!applied)
            {
                FlatLighting.Apply(_terrainEffect,_device,_atlas.Terrain(_world.Seasons.Current,_fancyGraphics),_world,camera,Brightness,.5f,atmosphere:true,rainAtmosphere:RainAtmosphere);
                applied = true;
            }
            for(int i=0;i<_industrialBuilder.VertexCount;i++){ref var v=ref _industrialBuilder.Vertices[i];v.Position+=at;v.Color=FlatLighting.Encode(v.Color,packed);}
            foreach(var pass in _terrainEffect.CurrentTechnique.Passes)TextureBatches.Draw(_industrialBuilder.Vertices,_industrialBuilder.TexturePages,_industrialBuilder.VertexCount,(page,start,count)=>{
                _terrainEffect.Parameters["Texture"].SetValue(_atlas.TerrainPage(page,_world.Seasons.Current,_fancyGraphics));pass.Apply();_device.DrawUserPrimitives(PrimitiveType.TriangleList,_industrialBuilder.Vertices,start,count/3);
            });
        }
    }
}
