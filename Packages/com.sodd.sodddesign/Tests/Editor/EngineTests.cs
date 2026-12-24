using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using static Sodd.Design.Tests.TestUtil;

namespace Sodd.Design.Tests
{
    public class EngineTests
    {
        [Test]
        public void HandleIsSafeAfterRelease()
        {
            var e = Headless();
            var a = MakeAsset(Event("h", "", Track(Region(0, 0.5f))));
            var inst = e.CreateInstance(a);
            Assert.IsTrue(inst.IsValid);
            inst.Start();
            Run(e, 0, 0.1);
            Assert.IsTrue(inst.IsPlaying);
            inst.Release();
            Run(e, 0.1, 2.0);
            Assert.IsFalse(inst.IsValid);
            inst.Stop(); inst.SetParameter("x", 1); inst.Release(); // no-ops seguros
            var again = e.CreateInstance(a);
            Assert.AreNotEqual(inst, again);
        }

        [Test]
        public void RegionsAreScheduledSampleAccurate()
        {
            var e = Headless();
            e.HeadlessClipLength = 2f;
            var a = MakeAsset(Event("s", "", Track(Region(0, 1) + "," + Region(0.5f, 1))));
            var inst = e.CreateInstance(a);
            e.Update(10.0, 0f);
            inst.StartAt(10.25);
            Run(e, 10.0, 10.8);
            var starts = new List<double>();
            for (int i = 0; i < e.VoiceCount; i++)
                if (e.GetVoice(i, out _, out double st, out double en, out _)) starts.Add(st);
            starts.Sort();
            Assert.AreEqual(2, starts.Count);
            Assert.AreEqual(10.25, starts[0], 1e-9);
            Assert.AreEqual(10.75, starts[1], 1e-9);
        }

        [Test]
        public void RecentTriggersReportRegionsAndSeedsNewestFirst()
        {
            var e = Headless();
            var a = MakeAsset(Event("trig", "", Track(Region(0, 0.3f) + "," + Region(0.2f, 0.3f))));
            var inst = e.CreateInstance(a);
            inst.Start();
            Run(e, 0, 0.4);
            var buf = new SoddTriggerInfo[16];
            int n = inst.GetRecentTriggers(buf);
            Assert.AreEqual(2, n);
            Assert.AreEqual(1, buf[0].region, "el más nuevo primero");
            Assert.AreEqual(0, buf[1].region);
            Assert.AreNotEqual(buf[0].seed, buf[1].seed, "cada disparo tiene su semilla");
            Assert.AreEqual(inst.Seed, buf[0].instanceSeed);
            inst.Release();
        }

        [Test]
        public void EventStopsWhenTimelineEnds()
        {
            var e = Headless();
            var a = MakeAsset(Event("end", "", Track(Region(0, 0.3f))));
            var inst = e.CreateInstance(a);
            bool stopped = false;
            inst.OnStopped += _ => stopped = true;
            inst.Start();
            Run(e, 0, 1.0);
            Assert.IsTrue(stopped);
            Assert.IsFalse(inst.IsPlaying);
        }

        [Test]
        public void LoopWrapsAndExitsOnCondition()
        {
            var e = Headless();
            e.HeadlessClipLength = 5f;
            var json = Event("loop", "\"parameters\": [{ \"name\": \"Go\", \"min\": 0, \"max\": 1 }], \"loopRegions\": [{ \"start\": 0, \"end\": 1, \"exitWhen\": { \"parameter\": \"Go\", \"op\": \"Greater\", \"value\": 0.5 } }], \"markers\": [{ \"name\": \"M\", \"time\": 0.5 }]",
                Track(Region(0, 1) + "," + Region(1, 0.5f)));
            var a = MakeAsset(json);
            var inst = e.CreateInstance(a);
            int markers = 0; bool exited = false, stopped = false;
            inst.OnMarker += (_, n) => { if (n == "M") markers++; };
            inst.OnLoopExit += (_, n) => exited = true;
            inst.OnStopped += _ => stopped = true;
            e.Update(0, 0);
            inst.StartAt(0.05);
            double t = Run(e, 0, 3.2);
            Assert.IsTrue(inst.IsPlaying, "debería seguir en loop");
            Assert.GreaterOrEqual(markers, 3);
            float pos = inst.TimelinePosition;
            Assert.That(pos, Is.InRange(0f, 1f));
            inst.SetParameter("Go", 1);
            t = Run(e, t, t + 2.5);
            Assert.IsTrue(exited);
            Assert.IsTrue(stopped);
        }

        [Test]
        public void VoiceStealingByPriority()
        {
            var e = Headless(voices: 2);
            e.HeadlessClipLength = 10f;
            var low = MakeAsset(Event("low", "\"priority\": 200", Track(Region(0, 10))));
            var high = MakeAsset(Event("high", "\"priority\": 10", Track(Region(0, 10))));
            var l1 = e.CreateInstance(low); l1.Start();
            var l2 = e.CreateInstance(low); l2.Start();
            Run(e, 0, 0.2);
            Assert.AreEqual(2, e.ActiveVoiceCount);
            var h = e.CreateInstance(high); h.Start();
            Run(e, 0.2, 0.4);
            Assert.AreEqual(2, e.ActiveVoiceCount);
            Assert.GreaterOrEqual(e.StatStolen, 1);
            var info = new SoddEngine.InstanceInfo[8];
            int n = e.GetInstances(info);
            bool highHasVoice = false;
            for (int i = 0; i < n; i++) if (info[i].path == "test/high" && info[i].voices == 1) highHasVoice = true;
            Assert.IsTrue(highHasVoice);
            // Un evento de menor prioridad no puede robarle a uno de mayor prioridad
            var l3 = e.CreateInstance(low); l3.Start();
            Run(e, 0.4, 0.6);
            n = e.GetInstances(info);
            for (int i = 0; i < n; i++) if (info[i].path == "test/high") Assert.AreEqual(1, info[i].voices);
        }

        [Test]
        public void MaxInstancesOldestAndNone()
        {
            var e = Headless();
            e.HeadlessClipLength = 10f;
            var a = MakeAsset(Event("mi", "\"maxInstances\": 2, \"stealMode\": \"Oldest\"", Track(Region(0, 10))));
            var i1 = e.CreateInstance(a); i1.Start(); Run(e, 0, 0.1);
            var i2 = e.CreateInstance(a); i2.Start(); Run(e, 0.1, 0.2);
            var i3 = e.CreateInstance(a); i3.Start(); Run(e, 0.2, 0.3);
            Assert.IsFalse(i1.IsPlaying);
            Assert.IsTrue(i2.IsPlaying && i3.IsPlaying);

            var b = MakeAsset(Event("mn", "\"maxInstances\": 1, \"stealMode\": \"None\"", Track(Region(0, 10))));
            var j1 = e.CreateInstance(b); j1.Start();
            var j2 = e.CreateInstance(b); j2.Start();
            Run(e, 0.3, 0.4);
            Assert.IsTrue(j1.IsPlaying);
            Assert.IsFalse(j2.IsPlaying);
        }

        [Test]
        public void CooldownBlocksSpam()
        {
            var e = Headless();
            var a = MakeAsset(Event("cd", "\"cooldown\": 0.5", Track(Region(0, 0.1f))));
            var i1 = e.CreateInstance(a); i1.Start();
            Run(e, 0, 0.1);
            var i2 = e.CreateInstance(a); i2.Start();
            Assert.IsFalse(i2.IsPlaying);
            Run(e, 0.1, 0.7);
            var i3 = e.CreateInstance(a); i3.Start();
            Assert.IsTrue(i3.IsPlaying);
        }

        [Test]
        public void RandomClipAvoidsRepeat()
        {
            var e = Headless(voices: 32, instances: 64);
            var json = Event("rc", "", "{ \"name\": \"T\", \"regions\": [{ \"start\": 0, \"length\": 0.1, \"instrument\": { \"type\": \"RandomClip\", \"avoidRepeat\": true, \"clips\": [\"a.wav\", \"b.wav\", \"c.wav\"] } }] }");
            var a = MakeAsset(json);
            int last = -1; double t = 0;
            var counts = new int[3];
            for (int k = 0; k < 60; k++)
            {
                var i = e.CreateInstance(a); i.Start(); i.Release();
                t = Run(e, t, t + 0.02);
                int pick = SoddEngine.LastPickedClip(a, 0, 0);
                Assert.AreNotEqual(last, pick);
                counts[pick]++;
                last = pick;
            }
            foreach (var c in counts) Assert.Greater(c, 5);
        }

        [Test]
        public void StopWithFadeOutAndBusVolume()
        {
            var e = Headless();
            e.HeadlessClipLength = 10f;
            var a = MakeAsset(Event("fo", "\"bus\": \"Music\"", Track(Region(0, 10))));
            var inst = e.CreateInstance(a); inst.Start();
            double t = Run(e, 0, 0.3);
            e.GetVoice(0, out _, out _, out _, out float g0);
            Assert.AreEqual(1f, g0, 1e-3f);
            e.Buses.Find("Music").Volume = -6.0206f;
            t = Run(e, t, t + 0.05);
            e.GetVoice(0, out _, out _, out _, out float g1);
            Assert.AreEqual(0.5f, g1, 1e-2f);
            inst.Stop(SoddStopMode.AllowFadeOut);
            Assert.IsTrue(inst.IsStopping);
            Run(e, t, t + 0.5);
            Assert.IsFalse(inst.IsPlaying);
        }

        [Test]
        public void GlobalParameterSeek()
        {
            var e = Headless();
            e.Parameters.Load(new[] { new SoddParameterDef { name = "I", min = 0, max = 1, seekSpeed = 2, isGlobal = true } });
            int id = e.Parameters.IndexOf("I");
            e.Parameters.Set(id, 1);
            e.Update(0, 0.25f);
            Assert.AreEqual(0.5f, e.Parameters.Get(id), 1e-4f);
            e.Update(0, 0.5f);
            Assert.AreEqual(1f, e.Parameters.Get(id), 1e-4f);
        }

        [Test]
        public void SnapshotBlendsBusVolume()
        {
            var s = SoddSettingsData.CreateDefault();
            s.snapshots = new[] { new SoddSnapshotDef { name = "Under", buses = new[] { new SoddSnapshotBus { bus = "SFX", volume = -12, lowpass = 500 } } } };
            var e = new SoddEngine(s, null);
            Assert.IsTrue(e.Snapshots.Set("Under", 1f));
            e.Update(0, 0.5f);
            var bus = e.Buses.Find("SFX");
            Assert.AreEqual(-6f, bus.snapshotDb, 0.01f);
            e.Update(0, 0.6f);
            Assert.AreEqual(500f, bus.EffectiveLowpass, 1f);
            Assert.IsFalse(e.Snapshots.Set("Nope", 0));
        }

        [Test]
        public void ZeroAllocationsInSteadyStateUpdate()
        {
            var e = Headless(voices: 16);
            e.HeadlessClipLength = 100f;
            var a = MakeAsset(Event("za", "\"volume\": { \"base\": 0, \"modulators\": [{ \"type\": \"LFO\", \"rate\": 2 }] }, \"loopRegions\": [{ \"start\": 0, \"end\": 0.5 }]", Track(Region(0, 0.5f))));
            for (int k = 0; k < 4; k++) { var i = e.CreateInstance(a); i.Start(); }
            double t = Run(e, 0, 2);
            long before = System.GC.GetAllocatedBytesForCurrentThread();
            t = Run(e, t, t + 2);
            long after = System.GC.GetAllocatedBytesForCurrentThread();
            Assert.AreEqual(0, after - before, "El Update del motor no debe allocar");
        }
    }
}

namespace Sodd.Design.Tests
{
    public class FmodCompatTests
    {
        [NUnit.Framework.Test]
        public void LegacyFmodGuidAndPathResolve()
        {
            const string id = "c7d97a7a-2fdf-4512-9faf-743c94bc8d1b";
            var g = SoddLegacyGuid.From(id);
            NUnit.Framework.Assert.AreEqual(id, g.ToString());
            var a = TestUtil.MakeAsset(TestUtil.Event("x", "", TestUtil.Track(TestUtil.Region(0, 1))).Replace("\"id\": \"x\"", "\"id\": \"" + id + "\"").Replace("test/x", "UI/LevelUp/Get_Damage"));
            SoddEvents.Register(a);
            try
            {
                NUnit.Framework.Assert.AreSame(a, new SoddEventReference { Guid = g }.Resolve());
                NUnit.Framework.Assert.AreSame(a, new SoddEventReference { Path = "event:/UI/LevelUp/Get Damage" }.Resolve());
                NUnit.Framework.Assert.AreSame(a, SoddEvents.Find("{" + id + "}"));
                NUnit.Framework.Assert.IsFalse(new SoddEventReference { Guid = g }.IsNull);
            }
            finally { SoddEvents.Unregister(a); }
        }

        [NUnit.Framework.Test]
        public void PitchScaleStartFromAndBusPaths()
        {
            var e = TestUtil.Headless();
            e.HeadlessClipLength = 10f;
            var a = TestUtil.MakeAsset(TestUtil.Event("sf", "", TestUtil.Track(TestUtil.Region(0, 4))));
            var inst = e.CreateInstance(a);
            inst.Pitch = 2f;
            e.Update(0, 0);
            inst.StartFrom(3f);
            TestUtil.Run(e, 0, 0.2);
            NUnit.Framework.Assert.That(inst.TimelinePosition, NUnit.Framework.Is.InRange(3f, 3.3f));
            NUnit.Framework.Assert.AreEqual(1, e.ActiveVoiceCount, "la región que ya empezó suena desde el offset");
            NUnit.Framework.Assert.AreSame(e.Buses.Master, e.Buses.Find("bus:/"));
            NUnit.Framework.Assert.AreSame(e.Buses.Find("SFX"), e.Buses.Find("bus:/SFX"));
            e.Buses.Find("SFX").Volume = -6.0206f;
            e.Buses.Find("SFX").VolumeLinear = 0.5f;
            e.Update(0.3, 0f);
            NUnit.Framework.Assert.AreEqual(0.25f, e.Buses.Find("SFX").EffectiveGain, 0.01f, "VolumeLinear multiplica encima del fader (como FMOD)");
        }

        [NUnit.Framework.Test]
        public void EmptyTrackBusFallsBackToEventBus()
        {
            var e = TestUtil.Headless();
            e.HeadlessClipLength = 4f;
            // Unity serializes a track without bus as "", not null.
            var a = TestUtil.MakeAsset(TestUtil.Event("mb", "\"bus\": \"Music\"", TestUtil.Track(TestUtil.Region(0, 4), "\"bus\": \"\"")));
            var inst = e.CreateInstance(a);
            inst.Start();
            TestUtil.Run(e, 0, 0.2);
            e.Buses.Find("Music").VolumeLinear = 0f;
            TestUtil.Run(e, 0.2, 0.3);
            float gain = -1f;
            for (int i = 0; i < e.VoiceCount; i++)
                if (e.GetVoice(i, out _, out _, out _, out float g)) gain = g;
            NUnit.Framework.Assert.AreEqual(0f, gain, 1e-4f, "the Music slider must silence a Music event whose track has an empty bus");
        }

        static int[] SequentialPicks(string scope)
        {
            var e = TestUtil.Headless();
            e.HeadlessClipLength = 0.1f;
            string region = "{ \"start\": 0, \"length\": 0.1, \"instrument\": { \"type\": \"Sequential\", \"sequenceScope\": \"" + scope + "\", \"clips\": [\"Assets/a.wav\", \"Assets/b.wav\", \"Assets/c.wav\"] } }";
            var a = TestUtil.MakeAsset(TestUtil.Event("seq" + scope, "", TestUtil.Track(region)));
            var first = e.CreateInstance(a);
            var second = e.CreateInstance(a);
            var picks = new System.Collections.Generic.List<int>();
            double t = 0;
            foreach (var inst in new[] { first, first, second, first })
            {
                inst.Start();
                t = TestUtil.Run(e, t, t + 0.3);
                picks.Add(SoddEngine.LastPickedClip(a, 0, 0));
            }
            return picks.ToArray();
        }

        [NUnit.Framework.Test]
        public void SequentialScopeGlobalSharesAndInstanceKeepsItsOwnOrder()
        {
            NUnit.Framework.CollectionAssert.AreEqual(new[] { 0, 1, 2, 0 }, SequentialPicks("Global"), "Global: one order for every instance");
            NUnit.Framework.CollectionAssert.AreEqual(new[] { 0, 1, 0, 2 }, SequentialPicks("Instance"), "Instance: each instance keeps its own order");
        }

        [NUnit.Framework.Test]
        public void ClipVolumeAddsToTheVoiceGain()
        {
            var e = TestUtil.Headless();
            e.HeadlessClipLength = 2f;
            string region = "{ \"start\": 0, \"length\": 1, \"instrument\": { \"type\": \"RandomClip\", \"clips\": [ { \"path\": \"Assets/a.wav\", \"volume\": -6.0206, \"pitch\": 12, \"startOffset\": 0.5 } ] } }";
            var a = TestUtil.MakeAsset(TestUtil.Event("clipprops", "", TestUtil.Track(region)));
            var clip = a.data.tracks[0].regions[0].instrument.clips[0];
            NUnit.Framework.Assert.AreEqual(12f, clip.pitch, 1e-4f);
            NUnit.Framework.Assert.AreEqual(0.5f, clip.startOffset, 1e-4f);
            var inst = e.CreateInstance(a);
            inst.Start();
            TestUtil.Run(e, 0, 0.2);
            float gain = -1f;
            for (int k = 0; k < e.VoiceCount; k++)
                if (e.GetVoice(k, out _, out _, out _, out float g)) gain = g;
            NUnit.Framework.Assert.AreEqual(0.5f, gain, 0.01f, "-6 dB on the clip halves the voice");
        }

        [NUnit.Framework.Test]
        public void CooldownIgnoresAStartTimeFromAnotherEngine()
        {
            var e = TestUtil.Headless();
            var a = TestUtil.MakeAsset(TestUtil.Event("cdstale", "\"cooldown\": 0.5", TestUtil.Track(TestUtil.Region(0, 0.1f))));
            a.lastStartTime = 300f;
            var inst = e.CreateInstance(a); inst.Start();
            NUnit.Framework.Assert.IsTrue(inst.IsPlaying);
        }

        [NUnit.Framework.Test]
        public void InstanceCanIgnoreTheCooldown()
        {
            var e = TestUtil.Headless();
            var a = TestUtil.MakeAsset(TestUtil.Event("cdskip", "\"cooldown\": 0.5", TestUtil.Track(TestUtil.Region(0, 0.1f))));
            var first = e.CreateInstance(a); first.Start();
            TestUtil.Run(e, 0, 0.1);
            var second = e.CreateInstance(a); second.State.ignoreCooldown = true; second.Start();
            NUnit.Framework.Assert.IsTrue(second.IsPlaying);
        }

        [NUnit.Framework.Test]
        public void SoloPlaysOnlyTheChosenClipOfTheChosenRegion()
        {
            var e = TestUtil.Headless();
            string multi = "{ \"start\": 0, \"length\": 1, \"instrument\": { \"type\": \"RandomClip\", \"clips\": [ \"Assets/a.wav\", \"Assets/b.wav\", \"Assets/c.wav\" ] } }";
            var a = TestUtil.MakeAsset(TestUtil.Event("solo", "", TestUtil.Track(TestUtil.Region(0, 1f)) + "," + TestUtil.Track(multi)));
            for (int n = 0; n < 6; n++)
            {
                var inst = e.CreateInstance(a);
                inst.State.soloTrack = 1; inst.State.soloRegion = 0; inst.State.soloClip = 2;
                inst.Start();
                TestUtil.Run(e, n, n + 0.2);
                var log = new SoddTriggerInfo[4];
                int count = inst.GetRecentTriggers(log);
                NUnit.Framework.Assert.AreEqual(1, count, "only the solo region triggers");
                NUnit.Framework.Assert.AreEqual(1, log[0].track);
                NUnit.Framework.Assert.AreEqual(2, log[0].clip);
                inst.Stop(SoddStopMode.Immediate); inst.Release();
            }
        }

        [NUnit.Framework.Test]
        public void StealWhenFullTakesTheOldestSlotEvenWithStealModeNone()
        {
            var e = TestUtil.Headless();
            var a = TestUtil.MakeAsset(TestUtil.Event("full", "\"maxInstances\": 1, \"stealMode\": \"None\"", TestUtil.Track(TestUtil.Region(0, 1f))));
            var first = e.CreateInstance(a); first.Start();
            TestUtil.Run(e, 0, 0.1);
            var refused = e.CreateInstance(a); refused.Start();
            NUnit.Framework.Assert.IsFalse(refused.IsPlaying);
            var second = e.CreateInstance(a); second.State.stealWhenFull = true; second.Start();
            NUnit.Framework.Assert.IsTrue(second.IsPlaying);
            NUnit.Framework.Assert.IsFalse(first.IsPlaying);
        }
    }
}
