using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using HarmonyLib;
using Il2CppFusion;
using Il2CppFusion.Addons.Physics;
using MelonLoader;

[assembly: MelonInfo(typeof(GuestLite.Mod), "GuestLite", "0.4.0", "letulip")]
[assembly: MelonGame]

namespace GuestLite
{
    // A lighter co-op game for a guest (steps 1, 4 and 5 of docs/guest-netcode.md). A guest's game simulates every car of
    // the session, the wrecks too, and on every snapshot from the host simulates them all again over the ticks it runs
    // ahead (NetDiag 0.4.1, 17 November 2026: 8-16 ticks a snapshot, 2.1-2.4 ms a tick, about 0.1 ms of it a car; in
    // Algeria 10 cars, 7 of them wrecks, the frame 58-76 ms). This mod takes the cars far from this player's out of this
    // game's simulation (Fusion's NetworkRunner.SetIsSimulated, which a client may call in Host mode; Fusion's
    // NetworkRigidbody then makes the body kinematic and draws it from the host's snapshots, as it draws any proxy) and
    // puts each back before this player's car comes near (Far). When a host falls behind and Fusion stops this game's car
    // at its limit of a second ahead, it draws the car on as it went and eases it back once the host's state comes,
    // instead of a car that stands and then jumps (Bridge); since 0.4.0 it draws the other cars this game simulates on
    // the same way (Neighbours). And the cars' dangling parts – antennas, mud flaps, whip
    // lights – keep their own swing through Fusion's resimulations instead of swinging in jerks (Dangling). Only on a
    // guest, only this game: nothing goes to the network or the save, the host and the other players see no change, and it
    // can come out at any time.
    //
    // Each of the three parts runs behind a guard of its own here. A part catches what goes wrong while it runs; what it
    // cannot catch is its own code failing to compile – after a game update that took away a name it uses, .NET throws
    // at the call, outside the part's own try, and again on every call. Such a part is switched off for this run of the
    // game with one line in the log, and the others go on. The mod's one hook into the game, on Fusion's physics step, is
    // put in only on the first visit as a guest, so a game that only hosts or plays alone carries none.
    public class Mod : MelonMod
    {
        private static MelonPreferences_Category _prefs;
        internal static MelonPreferences_Entry<bool> On, Players, BridgeOn, BridgeOthers, DanglingOn;
        internal static MelonPreferences_Entry<float> OutBeyond, BackWithin, PlayersOutBeyond, PlayersBackWithin, BridgeMax;

        // this mod's own logger: every line under [GuestLite], with no search of the call stack for the mod's name
        internal static MelonLogger.Instance Log = new("GuestLite");

        private static bool _farDead, _bridgeDead, _danglingDead;
        private static bool _stepHooked, _stepHookFailed;
        private static HarmonyLib.Harmony _harmony;

        public override void OnInitializeMelon()
        {
            Log = LoggerInstance;
            _harmony = HarmonyInstance;
            _prefs = MelonPreferences.CreateCategory("GuestLite");
            On = _prefs.CreateEntry("FarCarsOut", true,
                description: "In someone else's co-op game, the cars far from this player's leave this game's simulation and are drawn from the host's snapshots; false keeps the game's way");
            Players = _prefs.CreateEntry("PlayersCarsToo", true,
                description: "The other players' far cars leave the simulation as well as the wrecks, at their own distances (PlayersOutBeyond, PlayersBackWithin); false takes only the wrecks out");
            OutBeyond = _prefs.CreateEntry("OutBeyond", 150f,
                description: "Metres from this player's car beyond which a wreck leaves the simulation (no less than 50)");
            BackWithin = _prefs.CreateEntry("BackWithin", 120f,
                description: "Metres from this player's car within which a wreck comes back into the simulation (no less than 40, and at least 10 below OutBeyond, so a wreck at the edge doesn't flick)");
            PlayersOutBeyond = _prefs.CreateEntry("PlayersOutBeyond", 400f,
                description: "The same for another player's car: metres beyond which it leaves the simulation (no less than 50). Farther than a wreck's, because a moving car jumps along its path as it changes over, and at this distance that is not seen");
            PlayersBackWithin = _prefs.CreateEntry("PlayersBackWithin", 300f,
                description: "Metres within which another player's car comes back into the simulation (no less than 40, and at least 10 below PlayersOutBeyond)");
            BridgeOn = _prefs.CreateEntry("BridgeStalls", true,
                description: "In someone else's co-op game, when the host falls behind and Fusion stops this player's car to wait for it, the car is drawn on as it went (only on this screen) and eased back once the host's state comes; false leaves the car standing, then jumping");
            BridgeMax = _prefs.CreateEntry("BridgeMaxSeconds", 0.5f,
                description: "Seconds the bridge draws the car on at most (0.05 to 2); past that it holds it where it got to");
            BridgeOthers = _prefs.CreateEntry("BridgeOthers", true,
                description: "The other cars this game simulates are drawn on through a host's stall too, each as it went, so that a car beside this player's does not stand and then jump; false leaves them to the game. Works while this player drives and BridgeStalls is on");
            DanglingOn = _prefs.CreateEntry("DanglingParts", true,
                description: "In someone else's co-op game, the cars' dangling parts (antennas, mud flaps, whip lights, shackles, ropes, a pan) swing at their own pace: Fusion's resimulations no longer swing them again; false leaves them swinging in jerks");
            Log.Msg("GuestLite loaded");
        }

        public override void OnUpdate()
        {
            if (!_farDead)
            {
                try
                {
                    FarTick();
                }
                catch (Exception e)
                {
                    _farDead = Dead("the far cars, and with them the bridge and the dangling parts, are", e);
                }
            }
            if (!_bridgeDead)
            {
                try
                {
                    BridgeUpdate();
                }
                catch (Exception e)
                {
                    _bridgeDead = Dead("the bridge is", e);
                }
            }
            if (!_danglingDead)
            {
                try
                {
                    DanglingAfterTicks();
                }
                catch (Exception e)
                {
                    _danglingDead = Dead("the dangling parts are", e);
                }
            }
        }

        public override void OnLateUpdate()
        {
            if (_bridgeDead) return;
            try
            {
                BridgeLateUpdate();
            }
            catch (Exception e)
            {
                _bridgeDead = Dead("the bridge is", e);
            }
        }

        // from Far's pass: the bridge's car and the dangling parts' cars, behind the same guards
        internal static void TellBridge(NetworkObject car)
        {
            if (_bridgeDead) return;
            try
            {
                BridgeSetCar(car);
            }
            catch (Exception e)
            {
                _bridgeDead = Dead("the bridge is", e);
            }
        }

        internal static void TellNeighbours(List<NetworkObject> cars, NetworkObject driven)
        {
            if (_bridgeDead) return;
            try
            {
                NeighboursSetCars(cars, driven);
            }
            catch (Exception e)
            {
                _bridgeDead = Dead("the bridge is", e);
            }
        }

        internal static void TellDangling(List<NetworkObject> cars)
        {
            if (_danglingDead) return;
            try
            {
                DanglingSetCars(cars);
            }
            catch (Exception e)
            {
                _danglingDead = Dead("the dangling parts are", e);
            }
        }

        // before each tick's physics step. Nothing may leave this: an exception here would cost the game its physics step
        internal static void BeforeStep()
        {
            if (_danglingDead) return;
            try
            {
                DanglingBeforeStep();
            }
            catch (Exception e)
            {
                _danglingDead = Dead("the dangling parts are", e);
            }
        }

        // The physics step's hook, for the dangling parts. It goes in on the first visit as a guest that has them on and not
        // when the game starts: HarmonyX cannot take a detour off an IL2CPP method again, so a game that never is a guest never
        // gets one. False when it could not be put in
        internal static bool HookStep()
        {
            if (_stepHooked) return true;
            if (_stepHookFailed) return false;
            try
            {
                var original = AccessTools.Method(typeof(RunnerSimulatePhysics3D), nameof(RunnerSimulatePhysics3D.SimulatePrimaryScene));
                var prefix = AccessTools.Method(typeof(Mod), nameof(StepPrefix));
                if (original == null || prefix == null) throw new MissingMethodException("RunnerSimulatePhysics3D.SimulatePrimaryScene");
                _harmony.Patch(original, prefix: new HarmonyMethod(prefix));
                _stepHooked = true;
                Log.Msg("GuestLite: the hook on Fusion's physics step is in, for the dangling parts (put in on the first visit as a guest, not at the game's start)");
                return true;
            }
            catch (Exception e)
            {
                _stepHookFailed = true;
                Log.Warning($"GuestLite: the hook on Fusion's physics step did not go in ({e.GetType().Name}: {e.Message}): the dangling parts are left to the game");
                return false;
            }
        }

        private static void StepPrefix() => BeforeStep();

        // The calls themselves, never inlined: a part's code that cannot compile throws at the call, which is then inside
        // the caller's try above and nowhere else
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void FarTick() => Far.Tick();

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void BridgeUpdate() => Bridge.Update();

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void BridgeLateUpdate() => Bridge.LateUpdate();

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void BridgeSetCar(NetworkObject car) => Bridge.SetCar(car);

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void NeighboursSetCars(List<NetworkObject> cars, NetworkObject driven) => Neighbours.SetCars(cars, driven);

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void DanglingAfterTicks() => Dangling.AfterTicks();

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void DanglingSetCars(List<NetworkObject> cars) => Dangling.SetCars(cars);

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void DanglingBeforeStep() => Dangling.BeforeStep();

        private static bool Dead(string what, Exception e)
        {
            try
            {
                Log.Error($"GuestLite: {what} off for this run of the game: {e.GetType().Name}: {e.Message} – the game was " +
                          "probably updated, look for a newer GuestLite");
            }
            catch (Exception)
            {
                // the log itself failed: the part is off all the same
            }
            return true;
        }
    }
}
