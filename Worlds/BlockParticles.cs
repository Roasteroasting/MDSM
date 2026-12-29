using System;
using Microsoft.Xna.Framework;

namespace MDSM.Worlds;

// Fixed-capacity presentation pool. No entities, saves or chunk mesh updates.
public sealed class BlockParticles
{
    public struct Particle { public Vector3 Position,Velocity; public float Life,Size; public int Tile,Patch; public bool Spark,Smoke; }
    public const int Capacity=256;
    private readonly Particle[] _particles=new Particle[Capacity];
    private int _cursor;
    internal bool Suppressed { get; set; }
    internal void Reframe(Vector3 delta){for(int i=0;i<_particles.Length;i++)if(_particles[i].Life>0)_particles[i].Position+=delta;}
    public ReadOnlySpan<Particle> Active=>_particles;
    internal void Spark(Vector3 position)
    {
        if (Suppressed) return;
        _particles[_cursor++%Capacity]=new(){Position=position,Velocity=new((Random.Shared.NextSingle()-.5f)*.5f,.8f+Random.Shared.NextSingle()*.6f,(Random.Shared.NextSingle()-.5f)*.5f),
            Life=.5f+Random.Shared.NextSingle()*.3f,Size=.018f+Random.Shared.NextSingle()*.012f,Spark=true};
    }
    public void BurnPuff(Vector3 position)
    {
        if (Suppressed) return;
        for (int i = 0; i < 5; i++)
        {
            _particles[_cursor++ % Capacity] = new()
            {
                Position = position + new Vector3((Random.Shared.NextSingle() - .5f) * .18f, Random.Shared.NextSingle() * .12f, (Random.Shared.NextSingle() - .5f) * .18f),
                Velocity = new((Random.Shared.NextSingle() - .5f) * .9f, .9f + Random.Shared.NextSingle() * .8f, (Random.Shared.NextSingle() - .5f) * .9f),
                Life = .38f + Random.Shared.NextSingle() * .25f,
                Size = .024f + Random.Shared.NextSingle() * .014f,
                Spark = true
            };
        }
        for (int i = 0; i < 4; i++)
        {
            _particles[_cursor++ % Capacity] = new()
            {
                Position = position + new Vector3((Random.Shared.NextSingle() - .5f) * .22f, .05f + Random.Shared.NextSingle() * .14f, (Random.Shared.NextSingle() - .5f) * .22f),
                Velocity = new((Random.Shared.NextSingle() - .5f) * .45f, .55f + Random.Shared.NextSingle() * .35f, (Random.Shared.NextSingle() - .5f) * .45f),
                Life = .55f + Random.Shared.NextSingle() * .35f,
                Size = .045f + Random.Shared.NextSingle() * .02f,
                Smoke = true
            };
        }
    }
    internal static float FindWaterSurfaceY(World world, Vector3 pos)
    {
        long wx = (long)Math.Floor(world.OriginX + pos.X);
        long wz = (long)Math.Floor(world.OriginZ + pos.Z);
        int baseY = (int)MathF.Floor(pos.Y);
        float best = pos.Y;
        for (int dy = 2; dy >= -1; dy--)
        {
            int wy = baseY + dy;
            if (wy < world.MinY || wy >= world.MaxY) continue;
            BlockType b = world.GetBlock(wx, wy, wz);
            if (Water.IsWater(b))
            {
                best = wy + Water.Height(b) + 0.04f;
                return best;
            }
        }
        return best;
    }
    public void Burst(BlockType block,Vector3 position,bool landing=false)
    {
        if (Suppressed || !Blocks.IsRenderable(block)||Lava.Fluid(block))return;
        int count=landing?7:24;
        for(int i=0;i<count;i++)
        {
            float x=Random.Shared.NextSingle()-.5f,z=Random.Shared.NextSingle()-.5f;
            _particles[_cursor++%Capacity]=new(){Position=position+new Vector3(x,landing?.03f:Random.Shared.NextSingle()-.5f,z),
                Velocity=new(x*3,landing?1+Random.Shared.NextSingle():1+Random.Shared.NextSingle()*3,z*3),
                Life=landing?.28f:.55f+Random.Shared.NextSingle()*.3f,Size=landing?.045f:.065f,
                Tile=Blocks.Tile(block,Vector3.Up),Patch=Random.Shared.Next(64)};
        }
    }
    public void Update(World world,float dt)
    {
        if(!float.IsFinite(dt)||dt<=0)return;
        for(int i=0;i<_particles.Length;i++)
        {
            ref Particle p=ref _particles[i];if(p.Life<=0)continue;
            p.Life=Math.Max(0,p.Life-dt);
            if(p.Spark||p.Smoke)p.Velocity*=MathF.Exp(-1.2f*dt);
            else p.Velocity.Y-=12*dt;
            Vector3 next=p.Position+p.Velocity*dt;
            if(world.IsSolid((int)MathF.Floor(next.X),(int)MathF.Floor(next.Y),(int)MathF.Floor(next.Z)))
            {p.Velocity*=.2f;p.Velocity.Y=0;}
            else p.Position=next;
        }
    }
}
