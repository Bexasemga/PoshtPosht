using System;
using Unity.Profiling;
using UnityEngine;

namespace Posht.DevTools
{
    /// <summary>
    /// Счётчики производительности (Фаза 1): кадр, draw calls, batches, SetPass, треугольники, тени, GC за кадр.
    /// ProfilerRecorder работает и в обычной (не Development) сборке. Один экземпляр на панель/smoke-тест; Dispose в конце.
    /// </summary>
    public sealed class PerfStats : IDisposable
    {
        ProfilerRecorder _draw, _batches, _setPass, _tris, _verts, _shadow, _gcAlloc, _mainThread;
        readonly float[] _frames = new float[120];
        int _frameIdx, _frameCount;

        public PerfStats()
        {
            _draw = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Draw Calls Count");
            _batches = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Batches Count");
            _setPass = ProfilerRecorder.StartNew(ProfilerCategory.Render, "SetPass Calls Count");
            _tris = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Triangles Count");
            _verts = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Vertices Count");
            _shadow = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Shadow Casters Count");
            _gcAlloc = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "GC Allocated In Frame");
            _mainThread = ProfilerRecorder.StartNew(ProfilerCategory.Internal, "Main Thread", 15);
        }

        /// <summary>Вызывать раз в кадр (Update).</summary>
        public void Tick(float unscaledDeltaTime)
        {
            _frames[_frameIdx] = unscaledDeltaTime * 1000f;
            _frameIdx = (_frameIdx + 1) % _frames.Length;
            if (_frameCount < _frames.Length) _frameCount++;
            SampleTimings();
        }

        public long DrawCalls => _draw.LastValue;
        public long Batches => _batches.LastValue;
        public long SetPass => _setPass.LastValue;
        public long Triangles => _tris.LastValue;
        public long Vertices => _verts.LastValue;
        public long ShadowCasters => _shadow.LastValue;
        public long GcBytesThisFrame => _gcAlloc.LastValue;
        /// <summary>Время главного потока CPU, мс (среднее по последним кадрам; 0 — счётчик недоступен).</summary>
        public double MainThreadMs
        {
            get
            {
                int n = _mainThread.Count; if (n == 0) return 0;
                double sum = 0; for (int i = 0; i < n; i++) sum += _mainThread.GetSample(i).Value;
                return sum / n * 1e-6;
            }
        }
        public bool RenderCountersAvailable => _draw.Valid && _draw.LastValue > 0;
        /// <summary>Счётчики GC Alloc и Batches работают только в Development-сборке и редакторе.</summary>
        public static bool DevCountersAvailable => Debug.isDebugBuild;

        readonly FrameTiming[] _timings = new FrameTiming[1];
        double _cpuMain, _cpuRender, _gpu;
        /// <summary>Чистое время CPU главного потока / потока рендера / GPU, мс (FrameTimingManager; 0 — недоступно).
        /// Нужно включённое PlayerSettings.enableFrameTimingStats (выставляют сборщики).</summary>
        public double CpuMainMs => _cpuMain;
        public double CpuRenderMs => _cpuRender;
        public double GpuMs => _gpu;

        void SampleTimings()
        {
            FrameTimingManager.CaptureFrameTimings();
            if (FrameTimingManager.GetLatestTimings(1, _timings) == 0) return;
            var t = _timings[0];
            const double k = 0.1; // сглаживание
            _cpuMain += (t.cpuMainThreadFrameTime - _cpuMain) * k;
            _cpuRender += (t.cpuRenderThreadFrameTime - _cpuRender) * k;
            _gpu += (t.gpuFrameTime - _gpu) * k;
        }

        /// <summary>Средний и худший кадр за последние ~2 с, мс.</summary>
        public void FrameMs(out float avg, out float worst)
        {
            avg = 0; worst = 0;
            if (_frameCount == 0) return;
            for (int i = 0; i < _frameCount; i++) { avg += _frames[i]; if (_frames[i] > worst) worst = _frames[i]; }
            avg /= _frameCount;
        }

        public void Dispose()
        {
            _draw.Dispose(); _batches.Dispose(); _setPass.Dispose(); _tris.Dispose(); _verts.Dispose();
            _shadow.Dispose(); _gcAlloc.Dispose(); _mainThread.Dispose();
        }
    }
}
