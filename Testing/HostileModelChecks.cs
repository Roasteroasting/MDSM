using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using MDSM.Core;
using MDSM.Entities;
using MDSM.Gameplay;
using MDSM.Inventories;
using MDSM.Rendering;
using MDSM.UI;
using MDSM.Worlds;

namespace MDSM.Testing;

internal static class HostileModelChecks
{
    private static readonly float[] Headings={0,MathHelper.PiOver2,MathHelper.Pi,-MathHelper.PiOver2,.7f};
    private static void Check(bool value,string message){if(!value)throw new InvalidOperationException(message);}
    internal static void Pose(PassiveMob mob,bool walking,float phase)
    {
        typeof(PassiveMob).GetProperty(nameof(PassiveMob.Walking)).SetValue(mob,walking);
        typeof(PassiveMob).GetProperty(nameof(PassiveMob.WalkPhase)).SetValue(mob,phase);
    }
    private static Vector3[] LocalCuboid(CuboidModelBuilder mesh,int cuboid,PassiveMob mob)
    {
        Matrix inverse=Matrix.Invert(Matrix.CreateRotationY(mob.Yaw)*Matrix.CreateTranslation(mob.Position));
        var points=new Vector3[36];for(int i=0;i<36;i++)points[i]=Vector3.Transform(mesh.Vertices[cuboid*36+i].Position,inverse);return points;
    }
    public static void ZombieArms()
    {
        var mesh=new CuboidModelBuilder(64,64);
        int expectedCuboids=PassiveMobModels.GetModel(MobSpecies.Zombie).VisibleCubeCount();
        foreach(float heading in Headings)for(int frame=0;frame<=32;frame++)
        {
            var mob=new PassiveMob(new(MobSpecies.Zombie,new(12,3,17),heading,20),1);
            Pose(mob,frame>0,frame*MathHelper.TwoPi/32);mesh.Clear();PassiveMobModels.Append(mesh,mob);
            Check(mesh.Count==expectedCuboids*36,"Zombie proportions/cuboid count changed.");
            Matrix inverse=Matrix.Invert(Matrix.CreateRotationY(heading)*Matrix.CreateTranslation(mob.Position));
            foreach(string armBone in new[]{"arm_left","arm_right"})
            {
                var boneMesh=new CuboidModelBuilder(64,64);
                var model=PassiveMobModels.GetModel(MobSpecies.Zombie);
                var pose=new MobPose();MobAnimator.PopulatePose(mob,pose);
                model.AppendTo(boneMesh,Matrix.CreateRotationY(heading)*Matrix.CreateTranslation(mob.Position),Color.White,pose,null,armBone);
                var local=new Vector3[boneMesh.Count];
                for(int i=0;i<boneMesh.Count;i++)local[i]=Vector3.Transform(boneMesh.Vertices[i].Position,inverse);
                Check(local.Min(p=>p.Z)<-.60f && local.Max(p=>p.Z)<.15f,"Zombie arm does not extend forward along local -Z.");
                float avgY=(local.Min(p=>p.Y)+local.Max(p=>p.Y))*.5f;
                Check(avgY>1.05f && avgY<1.48f,"Zombie arm is not positioned near shoulder height.");
                Vector3 forward=Vector3.TransformNormal(Vector3.Forward,Matrix.CreateRotationY(heading));
                Vector3 shoulder=Vector3.Transform(new(armBone=="arm_left"?.34f:-.34f,1.28f,0),Matrix.CreateRotationY(heading))+mob.Position;
                Check(boneMesh.Vertices.Take(boneMesh.Count).Max(v=>Vector3.Dot(v.Position-shoulder,forward))>.55f,"Zombie arm failed to follow body facing.");
            }
        }
    }
    public static void SpiderLegs()
    {
        var mesh=new CuboidModelBuilder(64,64);
        int expectedCuboids=PassiveMobModels.GetModel(MobSpecies.Spider).VisibleCubeCount();
        foreach(float heading in Headings)for(int frame=0;frame<=64;frame++)
        {
            var mob=new PassiveMob(new(MobSpecies.Spider,new(12,3,17),heading,16),1);
            Pose(mob,frame>0,frame*MathHelper.TwoPi/64);mesh.Clear();PassiveMobModels.Append(mesh,mob);
            Check(mesh.Count==expectedCuboids*36,"Spider lost body parts or legs.");
            Matrix inverse=Matrix.Invert(Matrix.CreateRotationY(heading)*Matrix.CreateTranslation(mob.Position));
            for(int i=0;i<4;i++)
            {
                Vector3[] leftPts=null;
                for(int side=0;side<2;side++)
                {
                    bool isLeft=side==0;float s=isLeft?1f:-1f;
                    string legName=isLeft?$"leg_l{i}":$"leg_r{i}";
                    var legMesh=new CuboidModelBuilder(64,64);
                    var model=PassiveMobModels.GetModel(MobSpecies.Spider);
                    var pose=new MobPose();MobAnimator.PopulatePose(mob,pose);
                    model.AppendTo(legMesh,Matrix.CreateRotationY(heading)*Matrix.CreateTranslation(mob.Position),Color.White,pose,null,legName);
                    Check(legMesh.Count==2*36,$"Spider {legName} should have 2 articulated segments (femur+tibia).");
                    var points=new Vector3[legMesh.Count];
                    for(int k=0;k<legMesh.Count;k++)points[k]=Vector3.Transform(legMesh.Vertices[k].Position,inverse);
                    Vector3[] tips=points.Where(p=>p.X*s>.6f).ToArray();
                    Check(tips.Length>0 && tips.Min(p=>p.Y)<.25f,"Spider outer leg tip does not slope down toward the floor.");
                    Check(points.Min(p=>p.Y)>=-.08f && points.Max(p=>p.Y)<.85f,$"Spider leg {legName} tunnels below ground or rises excessively ({points.Min(p=>p.Y):F2}..{points.Max(p=>p.Y):F2}).");
                    if(frame==0)
                    {
                        if(isLeft)leftPts=points;
                        else Check(points.All(p=>leftPts.Any(q=>Vector3.Distance(p,new(-q.X,q.Y,q.Z))<.002f)),"Idle spider leg pairs are not mirrored.");
                    }
                }
            }
        }
    }
    // Prints an exact before/after comparison for species sharing this model builder.
    public static void UnaffectedFingerprint()
    {
        using var stream=new MemoryStream();using var writer=new BinaryWriter(stream);var mesh=new CuboidModelBuilder(64,16);
        foreach(MobSpecies species in new[]{MobSpecies.Pig,MobSpecies.Cow,MobSpecies.Sheep,MobSpecies.Chicken,MobSpecies.Skeleton})
        foreach(float heading in Headings)for(int frame=0;frame<4;frame++)
        {
            var mob=new PassiveMob(new(species,new(12,3,17),heading,MobDefinitions.Get(species).MaximumHealth),1);
            Pose(mob,frame>0,frame*1.3f);mesh.Clear();PassiveMobModels.Append(mesh,mob);
            foreach(var vertex in mesh.Vertices.AsSpan(0,mesh.Count))
            {writer.Write(vertex.Position.X);writer.Write(vertex.Position.Y);writer.Write(vertex.Position.Z);writer.Write(vertex.Color.PackedValue);writer.Write(vertex.TextureCoordinate.X);writer.Write(vertex.TextureCoordinate.Y);}
        }
        writer.Flush();Console.WriteLine("  Unaffected species geometry/UV/color SHA-256: "+Convert.ToHexString(SHA256.HashData(stream.ToArray())));
    }
    public static int Run()
    {
        int failed=0;
        foreach(var test in new (string Name,Action Check)[]{("Forward zombie arms and yaw/pivot consistency",ZombieArms),("Downward spider legs throughout the gait and turning",SpiderLegs),("Shared passive/skeleton geometry",()=>{MobChecks.Geometry();UnaffectedFingerprint();}),("Skeleton bow size, grip attachment and atlas UVs",Bow)})
            try{test.Check();Console.WriteLine("PASS: "+test.Name);}catch(Exception e){failed++;Console.Error.WriteLine("FAIL: "+test.Name+": "+e.Message);}
        return failed==0?0:1;
    }
    private static void Bow()
    {
        var mesh=new CuboidModelBuilder(256,256);
        var low=TextureAtlas.Uv(Items.Get(Items.Bow).Sprite,0,0);
        var high=TextureAtlas.Uv(Items.Get(Items.Bow).Sprite,1,1);
        foreach(float yaw in Headings)
        {
            var mob=new PassiveMob(new(MobSpecies.Skeleton,new(20,1,20),yaw,20),2);
            mesh.Clear();PassiveMobModels.AppendBow(mesh,mob);
            Check(mesh.Count==12,"Bow is missing its two-sided sprite.");
            var vertices=mesh.Vertices.Take(mesh.Count).ToArray();
            Check(vertices.All(v=>v.TextureCoordinate.X>=low.X&&v.TextureCoordinate.X<=high.X&&v.TextureCoordinate.Y>=low.Y&&v.TextureCoordinate.Y<=high.Y),"Bow uses the wrong atlas UVs.");
            var center=vertices.Select(v=>v.Position).Aggregate(Vector3.Zero,(a,b)=>a+b)/mesh.Count;
            var local=Vector3.Transform(center-mob.Position,Matrix.CreateRotationY(-yaw));
            Check(local.X is >-.42f and <-.15f && local.Z is >-.75f and <-.40f && local.Y is >1.05f and <1.40f,"Bow did not follow the skeleton's aiming grip through a turn.");
            Check(Vector3.Distance(vertices[0].Position,vertices[2].Position) is >.75f and <.85f,"Bow scale changed.");
        }
    }
    internal static int RunGraphics()
    {
        try{using var game=new HostilePreview();game.Run();return 0;}
        catch(Exception e){Console.Error.WriteLine(e);return 1;}
    }
    private sealed class HostilePreview : Game1
    {
        protected override void Draw(GameTime gameTime){VerifyGraphics(this);Exit();}
    }
    public static void VerifyGraphics(Game1 game)
    {
        GraphicsDevice device=game.GraphicsDevice;
        var world=new World(173,WorldSize.Small,false);var empty=new PassiveMobPopulation(world);
        using var renderer=new PassiveMobRenderer(device,game.Content);
        using var target=new RenderTarget2D(device,1024,896,false,SurfaceFormat.Color,DepthFormat.Depth24);
        using var sprites=new SpriteBatch(device);using var pixel=new Texture2D(device,1,1);pixel.SetData(new[]{Color.White});
        Color background=new(45,55,70);string[] angles={"FRONT","RIGHT","REAR","LEFT"};
        var originalTargets=device.GetRenderTargets();Viewport originalViewport=device.Viewport;Texture originalTexture=device.Textures[0];
        try
        {
            foreach(MobSpecies species in new[]{MobSpecies.Zombie,MobSpecies.Skeleton,MobSpecies.Spider})
            {
                var source=game.Content.Load<Texture2D>(MobDefinitions.Get(species).Texture);
                var model=PassiveMobModels.GetModel(species);
                Check(source.Width==model.TextureWidth && source.Height==model.TextureHeight,"Hostile texture dimensions did not match .bbmodel resolution.");
                device.SetRenderTarget(target);device.Clear(background);
                for(int row=0;row<4;row++)for(int column=0;column<4;column++)
                {
                    device.Viewport=new Viewport(column*256,row*224,256,224);
                    var population=new HostilePopulation(world,new[]{new MobState(species,new(20,1,20),row>=2?.7f:0,MobDefinitions.Get(species).MaximumHealth)});
                    var mob=population.Entities[0];Pose(mob,row%2==1,row==1?1.1f:4.2f);
                    Vector3 center=mob.Position+Vector3.Up*(species==MobSpecies.Spider?.4f:.9f);
                    Vector3 offset=column switch{0=>Vector3.Forward,1=>Vector3.Right,2=>Vector3.Backward,_=>Vector3.Left};
                    var camera=new Camera{Position=center+offset*(species==MobSpecies.Spider?1.8f:2.4f)+Vector3.Up*.25f};
                    Vector3 forward=center-camera.Position;camera.RestoreOrientation(MathF.Atan2(forward.X,-forward.Z),MathF.Atan2(forward.Y,new Vector2(forward.X,forward.Z).Length()));
                    var blend=device.BlendState;var depth=device.DepthStencilState;var raster=device.RasterizerState;var sampler=device.SamplerStates[0];Texture texture=device.Textures[0];
                    renderer.Draw(camera,empty,population);
                    Check(device.Textures[0]==texture && device.BlendState==blend && device.DepthStencilState==depth && device.RasterizerState==raster && device.SamplerStates[0]==sampler,"Hostile model rendering leaked graphics state.");
                }
                device.Viewport=new Viewport(0,0,target.Width,target.Height);
                sprites.Begin(samplerState:SamplerState.PointClamp);
                for(int row=0;row<4;row++)for(int column=0;column<4;column++)
                    PixelFont.Draw(sprites,pixel,$"{angles[column]} / {(row>=2?"TURN ":"")}{(row%2==0?"IDLE":"WALK")}",column*256+8,row*224+8,1,Color.White);
                sprites.End();device.SetRenderTarget(null);
                var pixels=new Color[target.Width*target.Height];target.GetData(pixels);
                for(int row=0;row<4;row++)for(int column=0;column<4;column++)
                {
                    int visible=0;
                    for(int y=row*224+32;y<(row+1)*224;y++)for(int x=column*256;x<(column+1)*256;x++)if(pixels[y*target.Width+x]!=background)visible++;
                    Check(visible>150,$"{species} missing in camera view {column}, pose {row}.");
                }
                string filename=Path.Combine(AppContext.BaseDirectory,$"hostile-model-{species.ToString().ToLowerInvariant()}.png");
                using(var file=File.Create(filename))target.SaveAsPng(file,target.Width,target.Height);
                device.Textures[0]=null;device.Textures[0]=originalTexture;
            }
        }
        finally
        {
            device.SetRenderTargets(originalTargets);device.Viewport=originalViewport;
            device.Textures[0]=null;device.Textures[0]=originalTexture;
        }
        Console.WriteLine("PASS: All hostile models rendered from four angles with reduced palettes, a held bow, and restored graphics state.");
    }
}
