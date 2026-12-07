using System;
using System.Collections.Generic;
using Il2CppFusion;
using Il2CppFusion.Addons.Physics;
using UnityEngine;
using NQ = System.Numerics.Quaternion;
using NV = System.Numerics.Vector3;

namespace GuestLite
{
    // The bridge for the other cars this game simulates (since 0.4.0).
    //
    // When the host's state stops coming, Fusion stops this game's ticks at its limit, and every car this game simulates
    // stands on the screen until ticks run again, then jumps. Bridge draws the car this player drives on through such a
    // stall; the others stood still, and since this player's car and camera move on, a car driving beside it fell back
    // and then snapped forward. In the owner's session of 21 November 2026, 15 of 16 bridged stalls came while the host's
    // car was in this game's simulation, within 150 m of him.
    //
    // So each of the other simulated cars is drawn on by its own velocity the same way and eased back afterwards: the
    // same correction offset of the game's NetworkRigidbody, the same clock (a stall stops and starts the ticks of all
    // the cars at once) and the same return as Bridge's, only on this screen. It works while this player drives: it is
    // stepped from Bridge.Step.
    internal static class Neighbours
    {
        private enum Mode { Idle, Bridging, Returning }

        private sealed class Car
        {
            public NetworkObject Object;
            public NetworkRigidbodyBase Nrb;
            public Rigidbody Body;
            public Transform Drawn;          // what the game draws the car by: its interpolation target, or its root
            public IntPtr Ptr;               // the NetworkRigidbody object; the wrapper Nrb keeps it alive
            public int OffPos, OffRot;
            public string Name;
            public Mode Mode;
            public float Smoothing, GTau;
            public NV V, W, D, G0, Applied, DrawnPos;
            public NQ G0r, AppliedR, DrawnRot;
            public bool HaveDrawn;
        }

        private static readonly Dictionary<IntPtr, Car> Cars = new();   // by the NetworkObject's pointer
        private static readonly HashSet<IntPtr> Seen = new();
        private static readonly List<IntPtr> Gone = new();
        private const int MaxErrors = 3;
        private static bool _joined, _off, _stalled, _quiet, _firstTold, _unfitTold;
        private static float _frozen, _bridged, _lead;
        private static int _errors, _stalls, _carStalls, _carsMost, _resumed, _teleports, _bad;
        private static float _residualSum, _residualMax;

        internal static void Joined()
        {
            _joined = true;
            _off = _stalled = _quiet = _firstTold = _unfitTold = false;
            _frozen = _bridged = _lead = 0f;
            _errors = _stalls = _carStalls = _carsMost = _resumed = _teleports = _bad = 0;
            _residualSum = _residualMax = 0f;
            Cars.Clear();
        }

        internal static void Left()
        {
            if (!_joined) return;
            _joined = false;
            _stalled = false;
            Cars.Clear();
            if (_carStalls <= 0) return;
            float average = _resumed > 0 ? _residualSum / _resumed : 0f;
            Mod.Log.Msg($"GuestLite: the bridge for the other cars in this game: {_carStalls} time(s) a car drawn on, in {_stalls} " +
                            $"stall(s), up to {_carsMost} car(s) at once; {average:0.00} m from the game's car on average when Fusion " +
                            $"went on, at most {_residualMax:0.00} m" +
                            (_teleports > 0 ? $"; {_teleports} too far to ease (left to the game)" : ""));
        }

        // from Far's pass, twice a second: the cars in this game's simulation, and the one this player drives (Bridge's own)
        internal static void SetCars(List<NetworkObject> simulated, NetworkObject driven)
        {
            if (!_joined || _off) return;
            if (!Mod.BridgeOn.Value || !Mod.BridgeOthers.Value)
            {
                Cars.Clear();
                return;
            }
            try
            {
                Seen.Clear();
                foreach (var networked in simulated)
                {
                    if (networked == null) continue;
                    if (driven != null && networked.Pointer == driven.Pointer) continue;
                    IntPtr key = networked.Pointer;
                    Seen.Add(key);
                    if (Cars.ContainsKey(key)) continue;
                    var nrb = networked.GetComponent<NetworkRigidbodyBase>();
                    var body = networked.GetComponent<Rigidbody>();
                    if (nrb == null || body == null) continue;
                    IntPtr ptr = nrb.Pointer;
                    int pos = Bridge.Offset(ptr, "_correctionOffsetPosition"), rot = Bridge.Offset(ptr, "_correctionOffsetRotation");
                    if (pos < 0 || rot < 0)
                    {
                        if (!_unfitTold)
                        {
                            _unfitTold = true;
                            Mod.Log.Warning("GuestLite: the bridge leaves the other cars alone: the game's correction offset is not where it was");
                        }
                        continue;
                    }
                    var target = nrb._interpolationTarget;
                    Cars[key] = new Car
                    {
                        Object = networked,
                        Nrb = nrb,
                        Body = body,
                        Drawn = target != null ? target : networked.transform,
                        Ptr = ptr,
                        OffPos = pos,
                        OffRot = rot,
                        Name = networked.name,
                        Mode = Mode.Idle,
                        G0r = NQ.Identity,
                        AppliedR = NQ.Identity,
                        DrawnRot = NQ.Identity,
                    };
                }
                // a car that left this game's simulation or the session: a record dropped while it bridged or returned
                // leaves its offset to the game, which fades it
                Gone.Clear();
                foreach (var key in Cars.Keys)
                    if (!Seen.Contains(key)) Gone.Add(key);
                foreach (var key in Gone) Cars.Remove(key);
            }
            catch (Exception e)
            {
                Fail(e);
            }
        }

        // from Bridge.Step, every frame the bridge steps; alpha is Fusion's LocalAlpha in the last frame that had a tick
        internal static void Step(NetworkRunner runner, bool advanced, bool atLimit, float dt, float alpha, int rate)
        {
            _quiet = false;
            if (!_joined || _off || Cars.Count == 0)
            {
                _stalled = false;
                return;
            }
            try
            {
                if (_stalled && advanced)
                {
                    // ticks run again: each car is drawn from where it was carried on to and eased to the game's car
                    _stalled = false;
                    float now = Bridge.Alpha(runner);
                    foreach (var car in Cars.Values)
                    {
                        if (car.Mode == Mode.Bridging) Resume(car, dt, now, rate);
                        else if (car.Mode == Mode.Returning) Returning(car, dt);
                    }
                    return;
                }
                if (!_stalled && !advanced && atLimit)
                {
                    // a stall begins: the clock all the cars share, and every car that moves is drawn on from here
                    _stalled = true;
                    _frozen = 0f;
                    _bridged = 0f;
                    _lead = (1f - alpha) / rate;
                    int begun = 0;
                    foreach (var car in Cars.Values)
                        if (Begin(car)) begun++;
                    if (begun > 0) _stalls++;
                    _carsMost = Math.Max(_carsMost, begun);
                }
                if (_stalled)
                {
                    float max = Bridge.MaxSeconds();
                    float before = _bridged;
                    _frozen += dt;
                    float bridged = Math.Min(Math.Max(0f, _frozen - _lead), max);   // the bridge's own clock, as in Bridge.Bridging
                    float step = bridged - before;
                    _bridged = bridged;
                    foreach (var car in Cars.Values)
                    {
                        if (car.Mode == Mode.Bridging) Bridging(car, before, step, bridged, dt);
                        else if (car.Mode == Mode.Returning) Returning(car, dt);   // a slow car still on its way back from the last stall
                    }
                    return;
                }
                foreach (var car in Cars.Values)
                    if (car.Mode == Mode.Returning) Returning(car, dt);
            }
            catch (Exception e)
            {
                Fail(e);
            }
        }

        // Bridge does not step this frame (no car driven, or the bridge switched off): no stall is followed any more, and
        // what stands in the cars' offsets is left to the game, which fades it. Without this a stall that began before
        // this player left the car would be taken up again, stale, once a car is driven again
        internal static void Quiet()
        {
            if (_quiet) return;
            _quiet = true;
            _stalled = false;
            foreach (var car in Cars.Values) car.Mode = Mode.Idle;
        }

        // after the game drew the cars: where each bridged car is on the screen
        internal static void LateUpdate()
        {
            if (!_joined || _off || !_stalled) return;
            try
            {
                foreach (var car in Cars.Values)
                {
                    if (car.Mode != Mode.Bridging || car.Drawn == null) continue;
                    car.DrawnPos = Bridge.V(car.Drawn.position);
                    car.DrawnRot = Bridge.Q(car.Drawn.rotation);
                    car.HaveDrawn = true;
                }
            }
            catch (Exception e)
            {
                Fail(e);
            }
        }

        // a car drawn on from the stall's start, or left as it is (false): gone, no offset drawn by the game, or too slow
        private static bool Begin(Car car)
        {
            if (car.Object == null || car.Body == null || car.Nrb == null) return false;
            float smoothing = car.Nrb.CorrectionSmoothingTime;
            if (smoothing <= 0f) return false;                // the game draws no offset at all then
            var v = Bridge.V(car.Body.velocity);
            float speed = v.Length();
            if (speed < Bridge.MinSpeed) return false;
            car.Smoothing = smoothing;
            car.V = v;
            car.W = Bridge.V(car.Body.angularVelocity);
            car.D = NV.Zero;
            if (car.Mode == Mode.Returning)
            {
                // stopped again before it got back: the rest of the return fades on under the new bridge
                car.G0 = car.Applied;
                car.G0r = car.AppliedR;
                car.GTau = Bridge.ReturnTau;
            }
            else
            {
                // the game's own offset fades on with its own time constant
                car.G0 = ReadV(car, car.OffPos);
                car.G0r = ReadQ(car, car.OffRot);
                car.GTau = smoothing;
            }
            car.G0r = Bridge.Valid(car.G0r);
            car.Mode = Mode.Bridging;
            car.HaveDrawn = false;
            _carStalls++;
            if (!_firstTold)
            {
                _firstTold = true;
                Mod.Log.Msg($"GuestLite: the bridge draws the other cars on too: first '{car.Name}' at {speed * 3.6f:0} km/h");
            }
            return true;
        }

        private static void Bridging(Car car, float before, float step, float bridged, float dt)
        {
            if (car.Body == null || car.Nrb == null)
            {
                car.Mode = Mode.Idle;
                return;
            }
            // this frame's part, at its middle: the velocity turning with the car
            if (step > 0f) car.D += Bridge.Turn(car.V, car.W, before + step * 0.5f) * step;
            float fg = MathF.Exp(-_frozen / car.GTau);
            NV pos = car.G0 * fg + car.D;
            NQ rot = NQ.Normalize(Bridge.Spin(car.W, bridged) * Bridge.Pow(car.G0r, fg));
            Write(car, pos, rot, K(car, dt));
        }

        private static void Resume(Car car, float dt, float alpha, int rate)
        {
            if (car.Body == null || car.Drawn == null)
            {
                car.Mode = Mode.Idle;
                return;
            }
            if (!car.HaveDrawn)
            {
                // never drawn while bridged: nothing to ease from
                car.Mode = Mode.Idle;
                WriteV(car, car.OffPos, NV.Zero);
                WriteQ(car, car.OffRot, NQ.Identity);
                return;
            }
            bool held = _bridged >= Bridge.MaxSeconds();
            // where the bridge drew the car last frame, carried on over this one in the direction of the bridge's clock
            NV want = car.DrawnPos;
            NQ wantR = car.DrawnRot;
            if (!held)
            {
                want += Bridge.Turn(car.V, car.W, _bridged) * dt;
                wantR = NQ.Normalize(Bridge.Spin(car.W, dt) * wantR);
            }
            // where the game will draw its car this frame without an offset: its body after this frame's ticks, back by
            // the part of a tick its interpolation has not reached
            NV game = Bridge.V(car.Body.position) - Bridge.V(car.Body.velocity) * ((1f - alpha) / rate);
            NQ gameR = Bridge.Q(car.Body.rotation);
            NV r = want - game;
            NQ rr = NQ.Normalize(wantR * NQ.Inverse(gameR));
            float off = r.Length();
            if (off > Bridge.TeleportMetres || Bridge.Degrees(rr) > Bridge.TeleportDegrees)
            {
                _teleports++;
                car.Mode = Mode.Idle;
                WriteV(car, car.OffPos, NV.Zero);                 // no bridge drawn over a teleport
                WriteQ(car, car.OffRot, NQ.Identity);
                return;
            }
            _resumed++;
            _residualSum += off;
            _residualMax = Math.Max(_residualMax, off);
            car.Mode = Mode.Returning;
            Write(car, r, rr, K(car, dt));
        }

        private static void Returning(Car car, float dt)
        {
            if (car.Body == null || car.Nrb == null)
            {
                car.Mode = Mode.Idle;
                return;
            }
            // what the game left in its offset, as in Bridge.Returning: an offset back at exactly zero is the game's own
            // reset, and the return then goes on from what it drew
            NV now = ReadV(car, car.OffPos);
            NQ nowR = Bridge.Valid(ReadQ(car, car.OffRot));
            bool reset = now.LengthSquared() < 1e-8f && Bridge.Degrees(nowR) < 0.01f &&
                         (car.Applied.LengthSquared() >= 1e-8f || Bridge.Degrees(car.AppliedR) >= 0.01f);
            NV from = reset ? car.Applied : now;
            NQ fromR = reset ? car.AppliedR : nowR;
            float keep = MathF.Exp(-dt / Bridge.ReturnTau);
            NV r = from * keep;
            NQ rr = Bridge.Pow(fromR, keep);
            if (r.Length() < Bridge.DoneMetres && Bridge.Degrees(rr) < Bridge.DoneDegrees)
            {
                car.Mode = Mode.Idle;                             // what is left fades with the game's own smoothing
                return;
            }
            Write(car, r, rr, K(car, dt));
        }

        // what the game's render keeps of the car's offset this frame
        private static float K(Car car, float dt) => MathF.Exp(-dt / car.Smoothing);

        // into the game's offset, so that after its render's fade (k) exactly pos and rot are drawn
        private static void Write(Car car, NV pos, NQ rot, float k)
        {
            NV p = pos / k;
            NQ q = Bridge.Pow(rot, 1f / k);
            if (!Bridge.Finite(p.X) || !Bridge.Finite(p.Y) || !Bridge.Finite(p.Z) ||
                !Bridge.Finite(q.X) || !Bridge.Finite(q.Y) || !Bridge.Finite(q.Z) || !Bridge.Finite(q.W))
            {
                // rather no offset than a broken one
                car.Mode = Mode.Idle;
                car.Applied = NV.Zero;
                car.AppliedR = NQ.Identity;
                WriteV(car, car.OffPos, NV.Zero);
                WriteQ(car, car.OffRot, NQ.Identity);
                if (_bad++ == 0) Mod.Log.Warning("GuestLite: the bridge for the other cars came to a number that is not finite and let go of a car's offset");
                return;
            }
            WriteV(car, car.OffPos, p);
            WriteQ(car, car.OffRot, q);
            car.Applied = pos;
            car.AppliedR = rot;
        }

        private static void Fail(Exception e)
        {
            if (++_errors >= MaxErrors)
            {
                _off = true;
                _stalled = false;
                Cars.Clear();
                Mod.Log.Warning($"GuestLite: the bridge leaves the other cars to the game for this game after {_errors} errors, the last " +
                                    $"{e.GetType().Name}: {e.Message}");
                return;
            }
            Mod.Log.Warning($"GuestLite: the bridge for the other cars: {e.GetType().Name}: {e.Message}");
        }

        private static unsafe NV ReadV(Car car, int offset)
        {
            float* p = (float*)((byte*)car.Ptr + offset);
            return new NV(p[0], p[1], p[2]);
        }

        private static unsafe NQ ReadQ(Car car, int offset)
        {
            float* p = (float*)((byte*)car.Ptr + offset);
            return new NQ(p[0], p[1], p[2], p[3]);
        }

        private static unsafe void WriteV(Car car, int offset, NV v)
        {
            float* p = (float*)((byte*)car.Ptr + offset);
            p[0] = v.X;
            p[1] = v.Y;
            p[2] = v.Z;
        }

        private static unsafe void WriteQ(Car car, int offset, NQ q)
        {
            float* p = (float*)((byte*)car.Ptr + offset);
            p[0] = q.X;
            p[1] = q.Y;
            p[2] = q.Z;
            p[3] = q.W;
        }
    }
}
