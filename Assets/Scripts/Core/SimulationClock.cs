using System;

namespace TikTokBattleChaos.Core
{
    public class SimulationClock
    {
        public float DeltaTime { get; private set; }
        public float ElapsedTime { get; private set; }
        public int TickCount { get; private set; }

        public SimulationClock(float fixedDeltaTime = 0.05f)
        {
            DeltaTime = fixedDeltaTime > 0f ? fixedDeltaTime : 0.05f;
            Reset();
        }

        public void Tick()
        {
            ElapsedTime += DeltaTime;
            TickCount++;
        }

        public void Tick(float customDt)
        {
            DeltaTime = customDt;
            ElapsedTime += customDt;
            TickCount++;
        }

        public void Reset()
        {
            ElapsedTime = 0f;
            TickCount = 0;
        }
    }
}
