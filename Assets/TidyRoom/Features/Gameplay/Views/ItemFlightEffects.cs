using UnityEngine;
using UnityEngine.UI;

namespace Game.Views
{
    /// <summary>Independent soft particles around flying items, sharing a bounded canvas mesh.
    /// No connected trail geometry and no per-particle GameObjects.</summary>
    public sealed class ItemFlightEffects : MaskableGraphic
    {
        [SerializeField] private Color _sparkColor = Color.white;
        [SerializeField, Min(.05f)] private float _sparkLifetime = .27f;
        [SerializeField, Min(1f)] private float _emissionRate = 85f;
        [SerializeField, Min(0f)] private float _spread = 15f;
        [SerializeField, Min(1f)] private float _particleSize = 5.5f;
        private const int EmitterCount = 32, ParticleCount = 384;
        private struct Emitter { public RectTransform Target; public Vector2 Previous; public float Remainder; }
        private struct Spark
        {
            public Vector2 Position, Velocity;
            public float Age, Lifetime, Size, Rotation, Spin;
            public bool Star;
        }
        private readonly Emitter[] _emitters = new Emitter[EmitterCount];
        private readonly Spark[] _sparks = new Spark[ParticleCount];
        private int _nextSpark, _sequence;

        protected override void Awake() { base.Awake(); raycastTarget = false; }

        public int Follow(RectTransform target)
        {
            for (int i = 0; i < EmitterCount; i++)
            {
                if (_emitters[i].Target != null) continue;
                _emitters[i] = new Emitter { Target = target, Previous = rectTransform.InverseTransformPoint(target.position) };
                return i;
            }
            return -1;
        }

        public void StopFollowing(int index)
        {
            if (index >= 0 && index < EmitterCount) _emitters[index] = default;
        }

        public void ClearEffects()
        {
            System.Array.Clear(_emitters, 0, EmitterCount);
            System.Array.Clear(_sparks, 0, ParticleCount);
            _nextSpark = _sequence = 0;
            SetVerticesDirty();
        }

        protected override void OnDisable() { ClearEffects(); base.OnDisable(); }

        public void Burst(RectTransform target, bool completed = false)
        {
            Vector2 at = rectTransform.InverseTransformPoint(target.position);
            int count = completed ? 24 : 8;
            for (int i = 0; i < count; i++)
            {
                float angle = (i + .25f) * Mathf.PI * 2f / count;
                var direction = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
                Emit(at, direction * (completed ? 125f + i % 3 * 25f : 65f), completed ? 7f : 4f,
                    _sparkLifetime * (completed ? 1.7f : 1f), i % 3 == 0);
            }
            SetVerticesDirty();
        }

        // Local variation does not change the game's random stream.
        private float Variation()
        {
            float value = Mathf.Sin(++_sequence * 127.1f) * 43758.5453f;
            // Mono may keep value in double while Floor rounds it to float first: the difference can fall just below 0, and its
            // square root would put a NaN spark in the mesh ("Invalid AABB")
            return Mathf.Clamp01(value - Mathf.Floor(value));
        }

        private void Emit(Vector2 at, Vector2 velocity, float size, float lifetime, bool star)
        {
            _sparks[_nextSpark] = new Spark { Position = at, Velocity = velocity, Size = size, Lifetime = lifetime,
                Rotation = Variation() * Mathf.PI, Spin = (Variation() - .5f) * 5f, Star = star };
            _nextSpark = (_nextSpark + 1) % ParticleCount;
        }

        private void LateUpdate()
        {
            bool dirty = false;
            float dt = Time.deltaTime;
            for (int i = 0; i < ParticleCount; i++)
            {
                ref var spark = ref _sparks[i];
                if (spark.Lifetime <= 0f) continue;
                dirty = true;
                spark.Age += dt;
                if (spark.Age >= spark.Lifetime) { spark.Lifetime = 0f; continue; }
                spark.Position += spark.Velocity * dt;
                spark.Velocity.y -= 45f * dt;
                spark.Rotation += spark.Spin * dt;
            }
            for (int i = 0; i < EmitterCount; i++)
            {
                ref var emitter = ref _emitters[i];
                if (emitter.Target == null) continue;
                if (!emitter.Target.gameObject.activeInHierarchy) { emitter = default; continue; }
                Vector2 at = rectTransform.InverseTransformPoint(emitter.Target.position);
                Vector2 movement = at - emitter.Previous;
                if (movement.sqrMagnitude > .01f)
                {
                    emitter.Remainder += dt * _emissionRate;
                    int count = Mathf.Min(12, Mathf.FloorToInt(emitter.Remainder));
                    emitter.Remainder = Mathf.Repeat(emitter.Remainder, 1f);
                    for (int n = 0; n < count; n++)
                    {
                        float angle = Variation() * Mathf.PI * 2f;
                        var direction = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
                        Vector2 origin = Vector2.Lerp(emitter.Previous, at, (n + .5f) / count);
                        origin += direction * Mathf.Sqrt(Variation()) * _spread;
                        Emit(origin, direction * (12f + Variation() * 22f) - movement.normalized * 15f,
                            _particleSize * (.55f + Variation() * .8f), _sparkLifetime * (.65f + Variation() * .7f), Variation() > .78f);
                    }
                }
                dirty = true;
                emitter.Previous = at;
            }
            if (dirty) SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            foreach (var spark in _sparks)
            {
                if (spark.Lifetime <= 0f) continue;
                float k = spark.Age / spark.Lifetime;
                float size = spark.Size * Mathf.Lerp(1f, .15f, k * k);
                Color tint = _sparkColor;
                tint.a *= Mathf.Clamp01(k * 20f) * (1f - k);
                Particle(mesh, spark.Position, size, spark.Rotation, tint, spark.Star);
            }
        }

        private static void Particle(VertexHelper mesh, Vector2 at, float size, float rotation, Color tint, bool star)
        {
            int start = mesh.currentVertCount, sides = star ? 8 : 12;
            mesh.AddVert(at, tint, Vector2.zero);
            for (int ring = 0; ring < 2; ring++)
            {
                var edge = tint; edge.a *= ring == 0 ? .9f : 0f;
                for (int i = 0; i < sides; i++)
                {
                    float angle = rotation + i * Mathf.PI * 2f / sides;
                    float radius = size * (star && i % 2 == 1 ? .22f : 1f) * (ring == 0 ? .4f : 1.25f);
                    mesh.AddVert(at + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * radius, edge, Vector2.zero);
                }
            }
            for (int i = 0; i < sides; i++)
            {
                int next = (i + 1) % sides;
                mesh.AddTriangle(start, start + 1 + i, start + 1 + next);
                mesh.AddTriangle(start + 1 + i, start + 1 + sides + i, start + 1 + sides + next);
                mesh.AddTriangle(start + 1 + i, start + 1 + sides + next, start + 1 + next);
            }
        }
    }
}
