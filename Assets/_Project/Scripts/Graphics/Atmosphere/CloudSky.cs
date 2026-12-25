using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Posht.Graphics
{
    /// <summary>
    /// Объёмные облака. Рисуются не на экран, а в карту всего неба (полусфера в квадрате) по кусочкам: 1/16 карты за кадр, поэтому цена не зависит
    /// от разрешения экрана, а отражения, меню и съёмка видят то же небо. Между двумя последними картами плавный переход, а снос ветром доделывает
    /// шейдер неба — движение ровное. Из той же плотности рисуется тень на земле: «печенье» солнца вокруг камеры и глобальная карта для шейдеров,
    /// которые берут солнце сами (PoshtCloudShadow.hlsl). Скачок часов или погоды — карта считается сразу целиком. Ведёт <see cref="DayCycle"/>.
    /// </summary>
    public sealed class CloudSky
    {
        const int Tiles = 4, NoiseSize = 128, ShadowSize = 384;
        const float Window = 1500f, Base = 420f, Thick = 620f, Ground = 70000f;

        static int Id(string n) => Shader.PropertyToID(n);
        static readonly int VolId = Id("_PoshtCloudVol"), EyeId = Id("_PoshtCloudEye"), WindId = Id("_PoshtCloudWind"), SkyId = Id("_PoshtCloudSky"), LayerId = Id("_PoshtCloudLayer"),
            MapA = Id("_PoshtCloudMapA"), MapB = Id("_PoshtCloudMapB"), ShiftA = Id("_PoshtCloudShiftA"), ShiftB = Id("_PoshtCloudShiftB"), MixId = Id("_PoshtCloudMix"), LightId = Id("_PoshtCloudLight"),
            SliceId = Id("_CloudSlice"), SizeId = Id("_CloudMapSize"), SunId = Id("_CloudSunDir"),
            BoltMapId = Id("_PoshtBoltMap"), BoltId = Id("_PoshtBolt"), BoltAtId = Id("_PoshtBoltAt"), BoltA = Id("_CloudBoltA"), BoltB = Id("_CloudBoltB"),
            ShO = Id("_CloudShadowO"), ShR = Id("_CloudShadowR"), ShU = Id("_CloudShadowU"), ShL = Id("_CloudShadowL"),
            ShadowId = Id("_PoshtCloudShadow"), ShadowX = Id("_PoshtCloudShadowX"), ShadowY = Id("_PoshtCloudShadowY"), ShadowOn = Id("_PoshtCloudShadowOn");

        struct Shot { public RenderTexture Map; public Vector3 Eye; public Vector2 Wind; }

        Material _mat;
        CommandBuffer _cmd;
        RenderTexture _vol, _shadow, _bolt;
        Shot _old, _new, _next;
        Texture _cookieWas;
        Light _lit;
        int _size = 1536, _steps = 44, _tile, _cycle;
        bool _off, _ready, _asked;
        float _minutes, _age, _cirrus, _ahead, _seenAt;
        Vector2 _wind;
        SkyLook _look;

        /// <summary>Сколько солнца доходит до камеры сквозь облака 0..1 (блик и лучи).</summary>
        public float SunSeen { get; private set; } = 1f;
        float _seenGoal = 1f;
        /// <summary>То же без сглаживания (проверка: солнце на снимке за облаком — здесь около нуля).</summary>
        public float SunNow => _seenGoal;
        public bool Ready => _ready;
        /// <summary>Сколько раз карта считалась целиком за один кадр (проверка: в обычной игре — только при запуске и скачках часов).</summary>
        public int Jumps { get; private set; }

        public void SetTier(int t)
        {
            t = Mathf.Clamp(t, 0, 3);
            _steps = new[] { 30, 38, 46, 56 }[t];
            int size = new[] { 768, 1024, 1536, 2048 }[t];
            if (size == _size) return;
            _size = size;
            Drop(ref _old.Map); Drop(ref _new.Map); Drop(ref _next.Map);
            _ready = false;
        }

        const int BoltSize = 640;
        Vector3 _boltA, _boltB; Vector4 _boltAt; float _boltSeed, _boltAge = 9f, _boltPower; bool _boltNew, _boltLine;

        /// <summary>
        /// Молния: два разряда внутри туч на таком расстоянии (м) в сторону dir. line — виден ли сам разряд до земли.
        /// Свет по складкам туч считается один раз, дальше <see cref="Flicker"/> только мигает им.
        /// </summary>
        public void Strike(Vector3 eye, Vector3 dir, float distance, float power, bool line, float seed)
        {
            dir.y = 0f; dir = dir.sqrMagnitude > 1e-4f ? dir.normalized : Vector3.forward;
            var side = new Vector3(dir.z, 0f, -dir.x);
            _boltA = new Vector3(eye.x, Base + Thick * 0.16f, eye.z) + dir * distance;
            _boltB = _boltA + side * (Mathf.Lerp(240f, 520f, seed) * (seed > 0.5f ? 1f : -1f)) + dir * 160f + Vector3.up * (Thick * 0.16f);
            _boltAt = new Vector4(dir.x, dir.z, distance, Base - eye.y);
            _boltSeed = 1f + seed * 97f; _boltPower = power; _boltLine = line; _boltAge = 0f; _boltNew = true;
        }

        /// <summary>Удар, провал, угасание — и так дважды, второй разряд отстаёт.</summary>
        public static float Pulse(float age) => age < 0f ? 0f : age < 0.07f ? 1f : age < 0.12f ? 0.15f : age < 1f ? 0.8f * Mathf.Exp(-(age - 0.12f) * 7f) : 0f;

        void Flicker(float dt, float? hold)
        {
            _boltAge = hold ?? _boltAge + dt;
            float a = Pulse(_boltAge) + 0.45f * Pulse(_boltAge - 0.34f), b = 0.75f * Pulse(_boltAge - 0.16f) + 0.3f * Pulse(_boltAge - 0.55f);
            Shader.SetGlobalVector(BoltId, new Vector4(a, b, 0f, 0f) * (_boltPower * boltGlow) + new Vector4(0f, 0f, _boltLine ? a * a * _boltPower : 0f, _boltSeed));
            Shader.SetGlobalVector(BoltAtId, _boltAt);
        }

        /// <summary>Сила света молнии в тучах (подбор — variants.txt через DayCycle.boltGlow).</summary>
        float boltGlow = 5f;

        bool Prepare()
        {
            if (_off) return false;
            if (!_mat)
            {
                var sh = Resources.Load<Shader>("Shaders/CloudMap");
                if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null || !sh || !sh.isSupported || !SystemInfo.supports3DRenderTextures || !SystemInfo.SupportsRenderTextureFormat(RenderTextureFormat.ARGBHalf))
                { _off = true; return false; }
                _mat = new Material(sh) { hideFlags = HideFlags.HideAndDontSave };
                _cmd = new CommandBuffer { name = "Posht Clouds" };
            }
            if (!_vol || !_vol.IsCreated()) { Drop(ref _vol); BakeNoise(); _ready = false; }
            if (!Alive(ref _old.Map) | !Alive(ref _new.Map) | !Alive(ref _next.Map)) _ready = false;
            if (!_shadow || !_shadow.IsCreated())
            {
                Drop(ref _shadow);
                _shadow = Make(ShadowSize, RenderTextureFormat.R8, "PoshtCloudShadow");
            }
            return true;
        }

        bool Alive(ref RenderTexture rt)
        {
            if (rt && rt.IsCreated()) return true;
            Drop(ref rt);
            rt = Make(_size, RenderTextureFormat.ARGBHalf, "PoshtCloudMap");
            return false;
        }

        static RenderTexture Make(int size, RenderTextureFormat f, string name)
        {
            var rt = new RenderTexture(size, size, 0, f, RenderTextureReadWrite.Linear) { name = name, wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, hideFlags = HideFlags.HideAndDontSave };
            rt.Create();
            return rt;
        }

        static void Drop(ref RenderTexture rt)
        {
            if (!rt) return;
            rt.Release(); CoreUtils.Destroy(rt); rt = null;
        }

        /// <summary>Шум 128³ считает видеокарта — доли секунды, в проекте не лежит.</summary>
        void BakeNoise()
        {
            _vol = new RenderTexture(NoiseSize, NoiseSize, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear)
            { name = "PoshtCloudVol", dimension = TextureDimension.Tex3D, volumeDepth = NoiseSize, wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Bilinear, hideFlags = HideFlags.HideAndDontSave };
            _vol.Create();
            _cmd.Clear();
            for (int z = 0; z < NoiseSize; z++)
            {
                _cmd.SetRenderTarget(_vol, 0, CubemapFace.Unknown, z);
                _cmd.SetGlobalVector(SliceId, new Vector4((z + 0.5f) / NoiseSize, NoiseSize));
                _cmd.DrawProcedural(Matrix4x4.identity, _mat, 0, MeshTopology.Triangles, 3);
            }
            Run();
        }

        void Run() { var was = RenderTexture.active; UnityEngine.Graphics.ExecuteCommandBuffer(_cmd); RenderTexture.active = was; }

        public void Tick(DayCycle day, UniversalAdditionalLightData data, SkyLook look, Vector3 eye, float minutes, float shade)
        {
            if (!day.Sun || !Prepare()) { Shader.SetGlobalVector(MixId, Vector4.zero); return; }
            float dt = Application.isPlaying ? Time.deltaTime : 0f;
            var dir = new Vector2(WindField.Dir.x, WindField.Dir.z).normalized;
            _age += dt * (0.8f + 0.4f * day.CloudWind);
            _wind += dir * (day.cloudSpeed * Mathf.Max(0.25f, day.CloudWind) * dt);
            _cirrus += dt * 0.0011f * Mathf.Max(0.4f, day.CloudWind);
            float hop = Mathf.Abs(Mathf.DeltaAngle(minutes / 4f, _minutes / 4f)) * 4f;                          // минуты по кругу суток
            bool jump = !_ready || hop > 6f || Mathf.Abs(look.Cover - _look.Cover) > 0.08f || Mathf.Abs(look.Type - _look.Type) > 0.12f || (eye - _new.Eye).sqrMagnitude > 90f * 90f;
            if (!Mathf.Approximately(_ahead, day.cloudAhead)) { _wind += dir * (day.cloudAhead - _ahead); _ahead = day.cloudAhead; jump = true; }
            _minutes = minutes; _look = look;

            var light = -day.Sun.transform.forward;
            var look4 = new Vector4(look.Cover, look.Type, day.cloudThick, _steps);
            Shader.SetGlobalTexture(VolId, _vol);
            Shader.SetGlobalVector(LayerId, new Vector4(Base, Thick, day.cloudSize, Ground));
            Shader.SetGlobalVector(LightId, light);
            _cmd.Clear();
            if (jump)
            {
                Jumps++;
                Begin(eye, dir, look4, light);
                for (_tile = 0; _tile < Tiles * Tiles; _tile++) Tile();
                _cmd.CopyTexture(_next.Map, _old.Map);
                _old.Eye = _next.Eye; _old.Wind = _next.Wind;
                (_new, _next) = (_next, _new);
                _ready = true; _tile = 0;
            }
            else
            {
                if (_tile == 0) Begin(eye, dir, look4, light);
                Tile(); _tile++;
                if (_tile == Tiles * Tiles) { (_old, _new, _next) = (_new, _next, _old); _tile = 0; }
            }
            // дальше — «сейчас»: по этим числам считается тень и рисуется небо
            _cmd.SetGlobalVector(EyeId, new Vector4(eye.x, eye.y, eye.z, _age));
            _cmd.SetGlobalVector(WindId, new Vector4(_wind.x, _wind.y, dir.x, dir.y));
            _cmd.SetGlobalVector(SkyId, look4);
            Shadow(day.Sun, data, eye, light, shade);
            if (_boltNew)
            {
                _boltNew = false;
                if (!_bolt || !_bolt.IsCreated()) { Drop(ref _bolt); _bolt = Make(BoltSize, RenderTextureFormat.RGHalf, "PoshtCloudBolt"); }
                _cmd.SetGlobalVector(BoltA, new Vector4(_boltA.x, _boltA.y, _boltA.z, BoltSize)); _cmd.SetGlobalVector(BoltB, new Vector4(_boltB.x, _boltB.y, _boltB.z, day.boltRadius));
                _cmd.SetRenderTarget(_bolt);
                _cmd.DrawProcedural(Matrix4x4.identity, _mat, 3, MeshTopology.Triangles, 3);
                Shader.SetGlobalTexture(BoltMapId, _bolt);
            }
            boltGlow = day.boltGlow;
            Flicker(dt, day.BoltHold);
            Run();

            Shader.SetGlobalTexture(MapA, _old.Map); Shader.SetGlobalTexture(MapB, _new.Map);
            Shader.SetGlobalVector(ShiftA, Shift(_old, eye)); Shader.SetGlobalVector(ShiftB, Shift(_new, eye));
            Shader.SetGlobalVector(MixId, new Vector4(_tile / (float)(Tiles * Tiles), 1f, look.Cirrus, _cirrus));
            Seen(shade, dt);
        }

        Vector4 Shift(in Shot s, Vector3 eye) => eye - s.Eye - new Vector3(_wind.x - s.Wind.x, 0f, _wind.y - s.Wind.y);

        // вся карта снимается из одной точки и в один миг, хотя рисуется 16 кадров: иначе между кусками были бы швы
        Vector4 _sEye, _sWind, _sLook, _sLight;
        void Begin(Vector3 eye, Vector2 dir, Vector4 look, Vector3 light)
        {
            _next.Eye = eye; _next.Wind = _wind;
            _sEye = new Vector4(eye.x, eye.y, eye.z, _age); _sWind = new Vector4(_wind.x, _wind.y, dir.x, dir.y); _sLook = look; _sLight = light;
            _cycle = (_cycle + 1) & 1023;
        }

        void Tile()
        {
            int s = _size / Tiles;
            _cmd.SetGlobalVector(EyeId, _sEye); _cmd.SetGlobalVector(WindId, _sWind); _cmd.SetGlobalVector(SkyId, _sLook); _cmd.SetGlobalVector(SunId, _sLight);
            _cmd.SetGlobalVector(SizeId, new Vector4(_size, _cycle * 0.618034f % 1f));
            _cmd.SetRenderTarget(_next.Map, RenderBufferLoadAction.Load, RenderBufferStoreAction.Store);
            _cmd.SetViewport(new Rect(_tile % Tiles * s, _tile / Tiles * s, s, s));
            _cmd.DrawProcedural(Matrix4x4.identity, _mat, 1, MeshTopology.Triangles, 3);
        }

        void Shadow(Light sun, UniversalAdditionalLightData data, Vector3 eye, Vector3 light, float shade)
        {
            // в редакторе вне игры «печенье» солнца не трогаем: ссылка на временную карту уехала бы в сцену
            bool on = Application.isPlaying && data;
            Shader.SetGlobalFloat(ShadowOn, on ? 1f : 0f);
            if (!on) return;
            var t = sun.transform;
            Vector3 right = t.right, up = t.up, rel = eye - t.position;
            float cell = Window / ShadowSize, x = Vector3.Dot(rel, right), y = Vector3.Dot(rel, up);
            var off = new Vector2(Mathf.Round(x / cell) * cell, Mathf.Round(y / cell) * cell);
            var o = eye + right * (off.x - x) + up * (off.y - y);
            _cmd.SetRenderTarget(_shadow);
            if (shade < 0.005f || light.y < 0.02f) _cmd.ClearRenderTarget(false, true, Color.white);
            else
            {
                _cmd.SetGlobalVector(ShO, new Vector4(o.x, o.y, o.z, ShadowSize));
                _cmd.SetGlobalVector(ShR, right * Window); _cmd.SetGlobalVector(ShU, up * Window);
                _cmd.SetGlobalVector(ShL, new Vector4(light.x, light.y, light.z, shade));
                _cmd.DrawProcedural(Matrix4x4.identity, _mat, 2, MeshTopology.Triangles, 3);
            }
            if (sun.cookie != _shadow) { if (!_lit) { _lit = sun; _cookieWas = sun.cookie; } sun.cookie = _shadow; }
            data.lightCookieSize = new Vector2(Window, Window);
            data.lightCookieOffset = off;
            Shader.SetGlobalTexture(ShadowId, _shadow);
            Vector3 r = right / Window, u = up / Window;
            Shader.SetGlobalVector(ShadowX, new Vector4(r.x, r.y, r.z, 0.5f - Vector3.Dot(r, o)));
            Shader.SetGlobalVector(ShadowY, new Vector4(u.x, u.y, u.z, 0.5f - Vector3.Dot(u, o)));
        }

        /// <summary>Середина карты тени — это солнце над камерой: семь раз в секунду спрашиваем видеокарту, не за облаком ли оно.</summary>
        void Seen(float shade, float dt)
        {
            SunSeen = Mathf.MoveTowards(SunSeen, _seenGoal, dt * 0.8f);
            if (!Application.isPlaying || _asked || Time.unscaledTime - _seenAt < 0.15f || !SystemInfo.supportsAsyncGPUReadback) return;
            _seenAt = Time.unscaledTime;
            if (shade < 0.1f) { _seenGoal = 1f; return; }
            _asked = true;
            AsyncGPUReadback.Request(_shadow, 0, ShadowSize / 2, 1, ShadowSize / 2, 1, 0, 1, r =>
            {
                _asked = false;
                if (!r.hasError) _seenGoal = Mathf.Clamp01(1f - (1f - r.GetData<byte>()[0] / 255f) / shade);
            });
        }

        public void Release()
        {
            Shader.SetGlobalVector(MixId, Vector4.zero); Shader.SetGlobalVector(BoltId, Vector4.zero); Shader.SetGlobalFloat(ShadowOn, 0f);
            if (_lit) { _lit.cookie = _cookieWas; _lit = null; }
            Drop(ref _old.Map); Drop(ref _new.Map); Drop(ref _next.Map); Drop(ref _vol); Drop(ref _shadow); Drop(ref _bolt);
            CoreUtils.Destroy(_mat); _mat = null; _ready = false;
            _cmd?.Release(); _cmd = null;
        }
    }
}
