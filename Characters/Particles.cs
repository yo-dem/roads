using System.Numerics;
using Roads.Rendering;
using Silk.NET.OpenGL;

namespace Roads.Characters;

/// <summary>Particelle semplici: sbuffi di polvere ai passi e scintille del falò.</summary>
public sealed class Particles : IDisposable
{
    private struct P
    {
        public Vector3 Pos, Vel;
        public float Age, Life, Size, Spin;
        public bool Ember, Cloud, Shard, Smoke, Flame;
        public bool Settle; // polvere dello schianto: si gonfia, resta, poi si abbassa schiacciandosi a terra
        public float Dark;  // fumo: 0 grigio chiaro, 1 quasi nero
        public float Floor; // le schegge cadono fin qui e rimbalzano
    }

    private readonly List<P> _list = new();
    private readonly Random _rng = new();
    private readonly Mesh _dust, _ember, _cloud, _shard, _smoke, _smokeDark, _flame, _flameCore;

    public Particles(GL gl)
    {
        var mb = new MeshBuilder();
        mb.AddIcosphere(Vector3.Zero, Vector3.One * 0.5f, 0, new Vector3(0.92f, 0.88f, 0.78f));
        _dust = mb.Build(gl);
        mb = new MeshBuilder();
        mb.AddIcosphere(Vector3.Zero, Vector3.One * 0.5f, 0, new Vector3(0.93f, 0.85f, 0.68f));
        _cloud = mb.Build(gl);
        mb = new MeshBuilder();
        mb.AddBox(Vector3.Zero, Vector3.One, new Vector3(1f, 0.6f, 0.15f));
        _ember = mb.Build(gl);
        mb = new MeshBuilder();
        mb.AddBox(Vector3.Zero, new Vector3(1f, 0.6f, 1.4f), new Vector3(0.3f, 0.31f, 0.34f));
        _shard = mb.Build(gl);
        mb = new MeshBuilder();
        mb.AddIcosphere(Vector3.Zero, Vector3.One * 0.5f, 0, new Vector3(0.62f, 0.62f, 0.64f));
        _smoke = mb.Build(gl);
        mb = new MeshBuilder();
        mb.AddIcosphere(Vector3.Zero, Vector3.One * 0.5f, 0, new Vector3(0.2f, 0.2f, 0.22f));
        _smokeDark = mb.Build(gl);
        mb = new MeshBuilder();
        mb.AddIcosphere(Vector3.Zero, Vector3.One * 0.5f, 0, new Vector3(1f, 0.42f, 0.08f));
        _flame = mb.Build(gl);
        mb = new MeshBuilder();
        mb.AddIcosphere(Vector3.Zero, Vector3.One * 0.5f, 0, new Vector3(1f, 0.85f, 0.3f));
        _flameCore = mb.Build(gl);
    }

    /// <summary>
    /// Schegge di un palo abbattuto: pezzetti scuri che schizzano nella direzione dell'urto (<paramref name="dir"/>,
    /// la velocità dell'auto), ricadono a terra rimbalzando, più un po' di polvere.
    /// </summary>
    public void Shards(Vector3 at, Vector2 dir, float speed)
    {
        Vector2 d = speed > 1e-3f ? dir / speed : Vector2.UnitX;
        float floor = at.Y - 1.0f;
        for (int i = 0; i < 14; i++)
        {
            float push = speed * R(0.35f, 0.9f);
            _list.Add(new P
            {
                Pos = at + new Vector3(R(-0.15f, 0.15f), R(-0.8f, 0.9f), R(-0.15f, 0.15f)),
                Vel = new Vector3(d.X * push + R(-1.6f, 1.6f), R(1.2f, 3.6f), d.Y * push + R(-1.6f, 1.6f)),
                Life = R(0.9f, 1.6f),
                Size = R(0.06f, 0.14f),
                Spin = R(-9f, 9f),
                Shard = true,
                Floor = floor,
            });
        }
        Dust(at with { Y = floor + 0.1f }, 5);
    }

    private float R(float a, float b) => a + _rng.NextSingle() * (b - a);

    private Vector3 RandomDir()
    {
        float y = R(-1f, 1f), a = R(0f, MathF.Tau), r = MathF.Sqrt(1f - y * y);
        return new Vector3(MathF.Cos(a) * r, y, MathF.Sin(a) * r);
    }

    /// <summary>
    /// L'esplosione di un aereo: palla di fuoco (fiamme grandi che si allargano), fumo nero che sale, schegge che
    /// schizzano lungo la corsa (<paramref name="drift"/>, la velocità al momento dell'urto) e ricadono fino a
    /// <paramref name="floor"/>, scintille e uno sbuffo di polvere a terra.
    /// </summary>
    public void Explosion(Vector3 at, Vector3 drift, float floor)
    {
        for (int i = 0; i < 34; i++)
        {
            var d = RandomDir();
            _list.Add(new P
            {
                Pos = at + d * R(0f, 0.6f),
                Vel = drift * 0.15f + d * R(2f, 6.5f) + new Vector3(0f, R(0.5f, 2.5f), 0f),
                Life = R(0.45f, 1.0f),
                Size = R(0.45f, 1.1f),
                Spin = R(-6f, 6f),
                Flame = true,
                Dark = _rng.NextSingle(),
            });
        }
        for (int i = 0; i < 22; i++)
        {
            var d = RandomDir() with { Y = MathF.Abs(RandomDir().Y) };
            _list.Add(new P
            {
                Pos = at + d * R(0.2f, 1.2f),
                Vel = drift * 0.1f + d * R(1f, 3f) + new Vector3(0f, R(2f, 3.6f), 0f),
                Life = R(2.2f, 3.6f),
                Size = R(0.55f, 1.15f),
                Spin = R(-1f, 1f),
                Cloud = true,
                Smoke = true,
                Dark = R(0.25f, 0.8f),
            });
        }
        for (int i = 0; i < 40; i++)
        {
            var d = RandomDir();
            _list.Add(new P
            {
                Pos = at + d * 0.3f,
                Vel = drift * R(0.2f, 0.6f) + d * R(3f, 10f) + new Vector3(0f, R(2f, 6f), 0f),
                Life = R(2.2f, 3.4f),
                Size = R(0.06f, 0.2f),
                Spin = R(-12f, 12f),
                Shard = true,
                Floor = floor,
            });
        }
        Sparks(at, Vector3.UnitY, 18);
        for (int i = 0; i < 10; i++)
        {
            float a = R(0f, MathF.Tau);
            RoadDust(new Vector3(at.X, floor, at.Z) + new Vector3(MathF.Cos(a), 0f, MathF.Sin(a)) * R(0.5f, 2f),
                     new Vector3(MathF.Cos(a), 0.2f, MathF.Sin(a)) * 3f, 1f);
        }
    }

    /// <summary>
    /// La nuvola di polvere che copre il relitto: sbuffi grandi color terra attorno a <paramref name="at"/> (a terra) in
    /// un cerchio di raggio <paramref name="radius"/>. Si gonfiano in un attimo, restano sospesi per
    /// <paramref name="hold"/> secondi e poi si abbassano schiacciandosi al suolo fino a sparire.
    /// </summary>
    public void CrashDust(Vector3 at, float radius, int count, float size, float hold)
    {
        for (int i = 0; i < count; i++)
        {
            float a = R(0f, MathF.Tau), r = radius * MathF.Sqrt(_rng.NextSingle());
            var dir = new Vector3(MathF.Cos(a), 0f, MathF.Sin(a));
            _list.Add(new P
            {
                Pos = at + dir * r + new Vector3(0f, R(0.2f, 1.1f) * size, 0f),
                Vel = dir * R(0.3f, 1.2f) + new Vector3(0f, R(0.2f, 0.6f), 0f),
                Life = hold + R(1.8f, 2.3f),
                Size = size * R(0.75f, 1.25f),
                Spin = R(-0.5f, 0.5f),
                Cloud = true,
                Settle = true,
                Floor = at.Y,
                Dark = hold, // (qui: quanto resta sospesa)
            });
        }
    }

    public void Dust(Vector3 pos, int count = 3)
    {
        for (int i = 0; i < count; i++)
            _list.Add(new P
            {
                Pos = pos + new Vector3(R(-0.1f, 0.1f), 0.03f, R(-0.1f, 0.1f)),
                Vel = new Vector3(R(-0.5f, 0.5f), R(0.4f, 0.9f), R(-0.5f, 0.5f)),
                Life = R(0.35f, 0.55f),
                Size = R(0.12f, 0.2f),
                Spin = R(-3f, 3f),
            });
    }

    /// <summary>
    /// Nuvola di polvere sollevata da una gomma sullo sterrato: color terra, più grande e lenta degli sbuffi, resta
    /// sospesa dietro l'auto. <paramref name="back"/> è la direzione verso cui la gomma la lancia (all'indietro).
    /// </summary>
    public void RoadDust(Vector3 pos, Vector3 back, float strength)
    {
        _list.Add(new P
        {
            Pos = pos + new Vector3(R(-0.15f, 0.15f), 0.05f, R(-0.15f, 0.15f)),
            Vel = back * R(0.4f, 1.2f) * strength + new Vector3(R(-0.5f, 0.5f), R(0.35f, 0.9f), R(-0.5f, 0.5f)),
            Life = R(0.6f, 1.1f) * (0.6f + 0.4f * strength),
            Size = R(0.14f, 0.26f) * (0.7f + 0.5f * strength),
            Spin = R(-1.5f, 1.5f),
            Cloud = true,
        });
    }

    /// <summary>
    /// Fumo dal cofano di un'auto danneggiata: sbuffi grigi che salgono, si gonfiano e restano un po' indietro
    /// (<paramref name="drift"/> è la velocità dell'auto, che il fumo segue solo in parte). <paramref name="dark"/>
    /// 0..1: da grigio chiaro a quasi nero, quanto più l'auto è messa male.
    /// </summary>
    public void Smoke(Vector3 pos, Vector3 drift, float dark) =>
        _list.Add(new P
        {
            Pos = pos + new Vector3(R(-0.12f, 0.12f), 0f, R(-0.12f, 0.12f)),
            Vel = drift * 0.3f + new Vector3(R(-0.2f, 0.2f), R(0.8f, 1.4f), R(-0.2f, 0.2f)),
            Life = R(1.0f, 1.8f),
            Size = R(0.18f, 0.3f) * (0.8f + 0.5f * dark),
            Spin = R(-1.2f, 1.2f),
            Cloud = true,
            Smoke = true,
            Dark = dark,
        });

    /// <summary>
    /// Fiammella dal vano motore di un'auto messa malissimo: una lingua di fuoco luminosa (gialla dentro, arancione
    /// fuori) che sale veloce, tremola e si spegne in un attimo. <paramref name="drift"/> è la velocità dell'auto.
    /// </summary>
    public void Flame(Vector3 pos, Vector3 drift) =>
        _list.Add(new P
        {
            Pos = pos + new Vector3(R(-0.1f, 0.1f), 0f, R(-0.1f, 0.1f)),
            Vel = drift * 0.6f + new Vector3(R(-0.25f, 0.25f), R(1.4f, 2.6f), R(-0.25f, 0.25f)),
            Life = R(0.25f, 0.5f),
            Size = R(0.09f, 0.17f),
            Spin = R(-8f, 8f),
            Flame = true,
            Dark = _rng.NextSingle(), // (qui: quale delle due tinte)
        });

    /// <summary>Scintille del mozzo che striscia sull'asfalto (auto senza una ruota): schizzano via all'indietro.</summary>
    public void Sparks(Vector3 pos, Vector3 back, int count = 2)
    {
        for (int i = 0; i < count; i++)
            _list.Add(new P
            {
                Pos = pos + new Vector3(R(-0.05f, 0.05f), 0.02f, R(-0.05f, 0.05f)),
                Vel = back * R(1.5f, 3.5f) + new Vector3(R(-0.8f, 0.8f), R(0.5f, 1.6f), R(-0.8f, 0.8f)),
                Life = R(0.15f, 0.35f),
                Size = R(0.025f, 0.045f),
                Spin = R(-12f, 12f),
                Ember = true,
            });
    }

    public void Ember(Vector3 pos) =>
        _list.Add(new P
        {
            Pos = pos + new Vector3(R(-0.15f, 0.15f), 0.3f, R(-0.15f, 0.15f)),
            Vel = new Vector3(R(-0.2f, 0.2f), R(0.9f, 1.6f), R(-0.2f, 0.2f)),
            Life = R(0.8f, 1.4f),
            Size = R(0.05f, 0.08f),
            Spin = R(-6f, 6f),
            Ember = true,
        });

    public void Update(float dt)
    {
        for (int i = _list.Count - 1; i >= 0; i--)
        {
            var p = _list[i];
            p.Age += dt;
            if (p.Age >= p.Life) { _list.RemoveAt(i); continue; }
            p.Pos += p.Vel * dt;
            if (p.Shard)
            {
                p.Vel.Y -= 11f * dt; // le schegge cadono
                if (p.Pos.Y < p.Floor)
                {
                    p.Pos.Y = p.Floor;
                    p.Vel = new Vector3(p.Vel.X * 0.5f, MathF.Abs(p.Vel.Y) * 0.3f, p.Vel.Z * 0.5f);
                    p.Spin *= 0.5f;
                }
            }
            else if (p.Settle)
            {
                p.Vel *= MathF.Exp(-1.4f * dt);
                if (p.Age > p.Dark) p.Pos.Y += (p.Floor - p.Pos.Y) * Roads.World.Noise.Damp(1.8f, dt); // si abbassa
            }
            else p.Vel *= MathF.Exp((p.Smoke ? -0.6f : p.Flame ? -1f : p.Cloud ? -1.6f : -2.5f) * dt);
            if (p.Ember) p.Pos.X += MathF.Sin(p.Age * 7f + p.Spin) * 0.3f * dt;
            _list[i] = p;
        }
    }

    public void Collect(List<DrawItem> items)
    {
        foreach (var p in _list)
        {
            float t = p.Age / p.Life;
            float s = p.Size * (p.Shard ? 1f - Roads.World.Noise.Smooth(0.7f, 1f, t)
                : p.Ember ? 1f - t
                : p.Flame ? (1f - t) * (0.8f + 0.4f * MathF.Sin(p.Age * 40f + p.Spin)) // si restringe tremolando
                : p.Cloud ? MathF.Sqrt(MathF.Min(1f, t * 4f)) * (1f - t * t) * (1f + t)  // si gonfia e poi svanisce
                : MathF.Sin(MathF.PI * MathF.Min(1f, t * 1.3f + 0.15f)));
            float flat = 1f;
            if (p.Settle)
            {
                // Si gonfia in mezzo secondo, resta, poi si allarga un poco schiacciandosi a terra e svanisce
                float u = Math.Clamp((p.Age - p.Dark) / MathF.Max(p.Life - p.Dark, 0.1f), 0f, 1f);
                s = p.Size * Roads.World.Noise.Smooth(0f, 0.45f, p.Age) * (1f + 0.35f * u) * (1f - u * u);
                flat = 1f - 0.6f * u;
            }
            if (s <= 0.001f) continue;
            // Le fiamme sono lingue: più alte che larghe
            var scale = p.Flame ? Matrix4x4.CreateScale(s, s * 1.8f, s) : Matrix4x4.CreateScale(s, s * flat, s);
            var m = scale * Matrix4x4.CreateRotationY(p.Age * p.Spin)
                    * (p.Shard ? Matrix4x4.CreateRotationX(p.Age * p.Spin * 0.7f) : Matrix4x4.Identity) * Matrix4x4.CreateTranslation(p.Pos);
            var mesh = p.Shard ? _shard : p.Ember ? _ember : p.Flame ? (p.Dark > 0.45f ? _flame : _flameCore)
                     : p.Smoke ? (p.Dark > 0.5f ? _smokeDark : _smoke) : p.Cloud ? _cloud : _dust;
            items.Add(new DrawItem(mesh, m, p.Shard || p.Smoke ? 0f : p.Ember || p.Flame ? 1.3f : p.Cloud ? 0.15f : 0.3f, CastShadow: false));
        }
    }

    public void Dispose()
    {
        _dust.Dispose();
        _ember.Dispose();
        _cloud.Dispose();
        _shard.Dispose();
        _smoke.Dispose();
        _smokeDark.Dispose();
        _flame.Dispose();
        _flameCore.Dispose();
    }
}
