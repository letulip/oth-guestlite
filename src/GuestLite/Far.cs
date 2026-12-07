using System;
using System.Collections.Generic;
using Il2Cpp;
using Il2CppFusion;
using Il2CppVehiclePhysics;
using MelonLoader;
using UnityEngine;

namespace GuestLite
{
    // Twice a second in someone else's co-op game: every other car of the session (a NetworkObject with a VehicleBase, not
    // this player's: no input authority, not the car on the HUD) far from the car this player drives leaves this game's
    // simulation: a wreck beyond OutBeyond, coming back within BackWithin. Another player's car has larger distances of its
    // own (PlayersOutBeyond, PlayersBackWithin), because a moving car jumps along its path as it changes over (in the
    // owner's session of 21 November 2026 the host's car changed over eight times at 120-150 m, in view).
    //
    // What Fusion 2.1 does with it (the game's build of 31 October 2026, disassembled): NetworkRunner.SetIsSimulated
    // refuses only in Shared mode (this game runs Host mode); the object's InSimulation flag is cleared and each
    // ISimulationExit behaviour told, and NetworkRigidbody`2's SimulationExit makes its body kinematic; the object then
    // gets no FixedUpdateNetwork and no resimulation, and its NetworkRigidbody draws it between the host's snapshots like
    // any proxy. Back in, the flag is set and each ISimulationEnter behaviour told, but NetworkRigidbody has none, so this
    // mod makes the body dynamic and wakes it; the game sets the body's kinematic flag from the host's state on the next
    // snapshot anyway, this only spares the car the ticks until then. Nothing but a spawn and SetIsSimulated sets the
    // flag, so on a guest a car out of the simulation is one this mod took out: on every pass the game's own flag is
    // taken as the truth and this mod's record put right where it differs.
    //
    // A car that cannot be read is skipped for that pass and the others sorted as usual. After three passes failing in a
    // row every car goes back into the simulation and this part is left to the game for the rest of the visit.
    //
    // The log: the first pass of a visit in one line (it takes out every far car at once), then each car out and back on a
    // line of its own with its distance and, if its winch is on, the winch's state, and the state of a car a pass after it
    // came back – so that an error of the game's (the winch's NullReferenceException of 17 November 2026) can be set
    // against what this mod did and when.
    internal static class Far
    {
        private const float Every = 0.5f;
        private const float TellEvery = 30f;
        private const int SayLines = 40;    // lines a visit for single cars out and back
        private const int OffAfter = 3;     // passes failing in a row before the far cars are left to the game

        private sealed class Car
        {
            public NetworkObject Object;
            public Rigidbody Body;
            public VehicleWinchSystem Winch;
            public string Name;
            public bool Wreck, Out, CheckNext;
        }

        private static readonly Dictionary<uint, Car> Cars = new();
        private static readonly HashSet<uint> Seen = new();
        private static readonly List<uint> Gone = new();
        private static readonly List<NetworkObject> Vehicles = new(), Simulated = new();
        private static float _next, _toldAt, _since, _sweepNearest;
        private static bool _client, _offTold, _firstPassDone, _capTold;
        private static bool _off;           // this part left to the game for this visit, after errors
        private static int _errors, _carErrors, _failedInARow, _mended;
        private static int _outMost, _takenOut, _wrecksOut, _broughtBack, _refused;
        private static int _windowOut, _windowBack, _said, _sweepOut, _sweepWrecks;

        public static void Tick()
        {
            try
            {
                var runner = OverlandNetworkRunner.Instance?.NetworkRunner;
                bool client = runner != null && runner.IsRunning && runner.IsClient && !runner.IsServer;
                if (client != _client)
                {
                    _client = client;
                    if (client) Joined();
                    else Left();
                }
                Dangling.Runner = client ? runner : null;
                if (!client) return;
                float now = Time.unscaledTime;
                if (now < _next) return;
                _next = now + Every;
                if (runner.LatestServerTick.Raw <= 0) return;   // the host's first state has not come yet
                Pass(runner, now);
            }
            catch (Exception e)
            {
                if (_errors++ < 3) Mod.Log.Warning($"GuestLite: {e.GetType().Name}: {e.Message}");
            }
        }

        // one pass: the session's cars gathered, the far ones sorted out and back, and whatever the sorting did the
        // bridge and the dangling parts told their cars
        private static void Pass(NetworkRunner runner, float now)
        {
            var hud = HUDManager.Instance;
            Transform drive = hud != null ? hud.carTransform : null;   // null only before this player's first car and between a car change or respawn and the new car
            NetworkObject driven = null;
            bool gathered = false;
            try
            {
                driven = Gather(runner, drive);
                gathered = true;
                if (_off) PutAllBack(runner);                           // left to the game after errors: whatever is still out goes back
                else if (!Mod.On.Value)
                {
                    int back = PutAllBack(runner);
                    if (!_offTold)
                    {
                        _offTold = true;
                        Mod.Log.Msg($"GuestLite: switched off (FarCarsOut = false): {back} car(s) back into the simulation");
                    }
                }
                else
                {
                    _offTold = false;
                    if (drive != null) Sort(runner, drive);
                    if (now - _toldAt >= TellEvery && _windowOut + _windowBack > 0) Tell(now);
                }
                _failedInARow = 0;
            }
            catch (Exception e)
            {
                Failed(runner, e);
            }
            if (!gathered) return;
            // whatever the sorting did: the bridge's car and the dangling parts' cars
            Mod.TellBridge(driven);
            TellSimulated();
            Mod.TellNeighbours(Simulated, driven);   // the cars in this game's simulation, for the bridge of the other cars
        }

        // the cars of Vehicles other than this player's: out beyond OutBeyond, back within BackWithin, each on its own so
        // that one car that cannot be read does not stop the others
        private static void Sort(NetworkRunner runner, Transform drive)
        {
            Vector3 here = drive.position;
            float wreckOut = OutBeyond(true), wreckBack = BackWithin(true);
            float playerOut = OutBeyond(false), playerBack = BackWithin(false);
            bool sweep = !_firstPassDone;                      // the first pass takes every far car out: told in one line
            _sweepOut = _sweepWrecks = 0;
            _sweepNearest = float.MaxValue;
            int outNow = 0;

            Seen.Clear();
            foreach (var networked in Vehicles)
            {
                try
                {
                    if (networked == null) continue;
                    var root = networked.transform;
                    if (root == drive || drive.IsChildOf(root)) continue;   // the car this player rides in
                    if (networked.HasInputAuthority) continue;               // this player's other car
                    uint id = networked.Id.Raw;
                    Seen.Add(id);
                    if (!Cars.TryGetValue(id, out var car) || car.Object == null || car.Object.Pointer != networked.Pointer)
                    {
                        string name = networked.name;
                        car = new Car
                        {
                            Object = networked,
                            Body = networked.GetComponent<Rigidbody>(),
                            Winch = networked.GetComponentInChildren<VehicleWinchSystem>(true),
                            Name = name,
                            Wreck = name.StartsWith("Broken_Car_", StringComparison.Ordinal),
                        };
                        Cars[id] = car;
                    }
                    bool simulated = networked.IsInSimulation;
                    if (car.Out == simulated)
                    {
                        // the game's own flag is the truth: a record made anew while its car was out, or a car something put back
                        car.Out = !simulated;
                        if (_mended++ == 0) Mod.Log.Msg($"GuestLite: '{car.Name}' was {(simulated ? "in" : "out of")} the simulation against this mod's record: the record put right");
                    }
                    bool wanted = car.Wreck || Mod.Players.Value;
                    float outBeyond = car.Wreck ? wreckOut : playerOut, backWithin = car.Wreck ? wreckBack : playerBack;
                    Vector3 there = root.position;
                    float dx = there.x - here.x, dy = there.y - here.y, dz = there.z - here.z;
                    float distance = (float)Math.Sqrt(dx * dx + dy * dy + dz * dz);

                    if (car.CheckNext)
                    {
                        car.CheckNext = false;
                        Say($"'{car.Name}' a pass after coming back: in the simulation {(simulated ? "yes" : "no")}, kinematic " +
                            $"{(car.Body == null ? "no body" : car.Body.isKinematic ? "yes" : "no")}, at {distance:0} m");
                    }
                    if (!car.Out)
                    {
                        if (wanted && distance > outBeyond) TakeOut(runner, car, distance, sweep);
                    }
                    else if (!wanted || distance < backWithin) BringBack(runner, car, distance, true);
                    else if (car.Body != null && !car.Body.isKinematic) car.Body.isKinematic = true;   // out: a still body, drawn from the host's snapshots
                    if (car.Out) outNow++;
                }
                catch (Exception e)
                {
                    if (_carErrors++ < 3) Mod.Log.Warning($"GuestLite: a car skipped in this pass: {e.GetType().Name}: {e.Message}");
                }
            }

            // the cars gone from the session (a wreck recovered, a player left)
            Gone.Clear();
            foreach (var id in Cars.Keys)
                if (!Seen.Contains(id)) Gone.Add(id);
            foreach (var id in Gone) Cars.Remove(id);

            _outMost = Math.Max(_outMost, outNow);

            if (!sweep) return;
            _firstPassDone = true;
            Mod.Log.Msg(_sweepOut == 0
                ? $"GuestLite: first pass: none of the {Cars.Count} other cars far enough to leave (wrecks beyond {wreckOut:0} m, players' cars beyond {playerOut:0} m)"
                : $"GuestLite: first pass: {_sweepOut} of the {Cars.Count} other cars out of this game's simulation ({_sweepWrecks} " +
                  $"wrecks, {_sweepOut - _sweepWrecks} players' cars), the nearest at {_sweepNearest:0} m");
        }

        private static void TakeOut(NetworkRunner runner, Car car, float distance, bool sweep)
        {
            if (!runner.SetIsSimulated(car.Object, false))
            {
                if (_refused++ < 3) Mod.Log.Warning($"GuestLite: Fusion would not take '{car.Name}' out of the simulation");
                return;                                                 // tried again on the next pass
            }
            if (car.Body != null && !car.Body.isKinematic) car.Body.isKinematic = true;
            car.Out = true;
            _takenOut++;
            _windowOut++;
            if (car.Wreck) _wrecksOut++;
            if (sweep)
            {
                _sweepOut++;
                if (car.Wreck) _sweepWrecks++;
                _sweepNearest = Math.Min(_sweepNearest, distance);
                return;
            }
            Say($"'{car.Name}' out of the simulation at {distance:0} m{WinchText(car)}");
        }

        private static bool BringBack(NetworkRunner runner, Car car, float distance, bool tell)
        {
            if (!runner.SetIsSimulated(car.Object, true))
            {
                if (_refused++ < 3) Mod.Log.Warning($"GuestLite: Fusion would not put '{car.Name}' back into the simulation: it stays drawn from the snapshots until the next pass tries again");
                return false;
            }
            car.Out = false;
            _broughtBack++;
            _windowBack++;
            Restore(car);
            if (!tell) return true;
            car.CheckNext = true;
            Say($"'{car.Name}' back into the simulation at {distance:0} m{WinchText(car)}");
            return true;
        }

        // every car this mod holds out goes back into the simulation, each on its own, so that one that cannot be put back
        // does not keep the others out
        private static int PutAllBack(NetworkRunner runner)
        {
            int back = 0;
            foreach (var car in Cars.Values)
            {
                try
                {
                    if (car.Object == null) continue;
                    if (car.Object.IsInSimulation)
                    {
                        car.Out = false;
                        continue;
                    }
                    if (BringBack(runner, car, 0f, false)) back++;
                }
                catch (Exception e)
                {
                    if (_carErrors++ < 3) Mod.Log.Warning($"GuestLite: '{car.Name}' not put back: {e.GetType().Name}: {e.Message}");
                }
            }
            return back;
        }

        // back in the simulation Fusion tells each ISimulationEnter behaviour, and NetworkRigidbody has none: the body is made
        // dynamic and woken here. The game sets the flag from the host's state on the next snapshot anyway; this only spares
        // the car the ticks until then
        private static void Restore(Car car)
        {
            if (car.Body == null) return;
            car.Body.isKinematic = false;
            car.Body.WakeUp();
        }

        // a pass that failed as a whole: told three times a visit; the same again pass after pass, and every car goes back as
        // the game had it and none is taken out any more in this game
        private static void Failed(NetworkRunner runner, Exception e)
        {
            if (_errors++ < 3) Mod.Log.Warning($"GuestLite: the far cars: {e.GetType().Name}: {e.Message}");
            if (_off || ++_failedInARow < OffAfter) return;
            _off = true;
            int back = 0;
            try
            {
                back = PutAllBack(runner);
            }
            catch (Exception)
            {
                // each car is tried again on every pass while this part is off
            }
            Mod.Log.Warning($"GuestLite: the far cars are left to the game for this game after {OffAfter} passes that failed in a row: {back} car(s) back into the simulation");
        }

        // the car's own winch, when it is on: the state the host last sent (attached to another player's car, to a static
        // anchor or to a movable object)
        private static string WinchText(Car car)
        {
            if (car.Winch == null) return "";
            try
            {
                var state = car.Winch.WinchState;
                return state == VehicleWinchSystem.WinchStates.Disabled ? "" : $", its winch {state}";
            }
            catch (Exception e)
            {
                return $", its winch not read ({e.GetType().Name})";
            }
        }

        // a line for a single car out or back, up to SayLines a visit
        private static void Say(string text)
        {
            if (_said < SayLines)
            {
                _said++;
                Mod.Log.Msg("GuestLite: " + text);
                return;
            }
            if (_capTold) return;
            _capTold = true;
            Mod.Log.Msg($"GuestLite: {SayLines} lines of single cars out and back in this game; the rest only counted");
        }

        // the one scan of the session's objects in a pass: the cars into Vehicles, and the one this player sits in and
        // drives returned
        private static NetworkObject Gather(NetworkRunner runner, Transform drive)
        {
            Vehicles.Clear();
            NetworkObject driven = null;
            var objects = runner.GetAllNetworkObjects();
            int count = objects != null ? objects.Count : 0;
            for (int i = 0; i < count; i++)
            {
                var networked = objects[i];
                if (networked == null || networked.GetComponent<VehicleBase>() == null) continue;
                Vehicles.Add(networked);
                if (drive == null || !networked.HasInputAuthority) continue;
                var root = networked.transform;
                if (root == drive || drive.IsChildOf(root)) driven = networked;
            }
            return driven;
        }

        // the cars of Vehicles in this game's simulation, to the dangling parts
        private static void TellSimulated()
        {
            Simulated.Clear();
            foreach (var networked in Vehicles)
                if (networked != null && networked.IsInSimulation) Simulated.Add(networked);
            Mod.TellDangling(Simulated);
        }

        private static void Tell(float now)
        {
            int wrecks = 0, players = 0;
            foreach (var car in Cars.Values)
            {
                if (!car.Out) continue;
                if (car.Wreck) wrecks++;
                else players++;
            }
            Mod.Log.Msg($"GuestLite: out of the simulation now {wrecks} wreck(s) and {players} player's car(s) of the {Cars.Count} " +
                            $"other cars; in the last {now - _toldAt:0} s {_windowOut} taken out, {_windowBack} back");
            _toldAt = now;
            _windowOut = _windowBack = 0;
        }

        // The distances as used, a wreck's and another player's car's: a car leaves no nearer than 50 m and comes back no nearer
        // than 40 m and at least 10 m before the line it left at; the default where a value is not a number. The players' cars
        // have the larger ones: a moving car jumps along its path as it changes over (out of the simulation it is drawn in the
        // time of the host's snapshots, in it at this game's predicted tick), and at 300-400 m that is not seen
        internal static float OutBeyond(bool wreck)
        {
            float metres = wreck ? Mod.OutBeyond.Value : Mod.PlayersOutBeyond.Value;
            return float.IsNaN(metres) ? (wreck ? 150f : 400f) : Math.Max(metres, 50f);
        }

        internal static float BackWithin(bool wreck)
        {
            float metres = wreck ? Mod.BackWithin.Value : Mod.PlayersBackWithin.Value;
            if (float.IsNaN(metres)) metres = wreck ? 120f : 300f;
            return Math.Clamp(metres, 40f, OutBeyond(wreck) - 10f);
        }

        private static void Joined()
        {
            Cars.Clear();
            _since = Time.unscaledTime;
            _toldAt = _since;
            _next = 0f;
            _offTold = _firstPassDone = _capTold = _off = false;
            _errors = _carErrors = _failedInARow = _mended = 0;
            _outMost = _takenOut = _wrecksOut = _broughtBack = _refused = 0;
            _windowOut = _windowBack = _said = 0;
            Bridge.Joined();
            Dangling.Joined();
            Mod.Log.Msg("GuestLite: in someone else's co-op game: the far cars leave this game's simulation and are drawn from the host's " +
                        $"snapshots – the wrecks beyond {OutBeyond(true):0} m (back within {BackWithin(true):0} m), " +
                        (Mod.Players.Value
                            ? $"the other players' cars beyond {OutBeyond(false):0} m (back within {BackWithin(false):0} m)"
                            : "the other players' cars never") +
                        (Mod.On.Value ? "" : "; off now (FarCarsOut = false)"));
        }

        // no car is put back here: a Fusion runner keeps its role for its whole life, and when the host leaves the game
        // starts a new runner and the old runner's cars go with it, so the records are only dropped
        private static void Left()
        {
            Bridge.Left();
            Dangling.Left();
            Vehicles.Clear();
            Simulated.Clear();
            Cars.Clear();
            if (_since <= 0f) return;
            float seconds = Time.unscaledTime - _since;
            _since = 0f;
            var span = TimeSpan.FromSeconds(Math.Max(0f, seconds));
            Mod.Log.Msg($"GuestLite: left the co-op game after {(int)span.TotalMinutes}:{span.Seconds:00}: {_takenOut} car(s) taken " +
                            $"out ({_wrecksOut} wrecks, {_takenOut - _wrecksOut} players' cars), {_broughtBack} back, at most {_outMost} out at once" +
                            (_mended > 0 ? $"; the record put right {_mended} time(s)" : "") +
                            (_refused > 0 ? $"; refused {_refused} time(s)" : "") +
                            (_errors + _carErrors > 0 ? $"; {_errors + _carErrors} error(s)" : "") +
                            (_off ? "; left to the game after errors" : ""));
        }
    }
}
