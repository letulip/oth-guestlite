# A guest's lag in co-op: what a client-only mod can change

Research of 16–17 November 2026, read-only: the game's code (build of 31 October 2026, disassembled with names; the
interop of 13 November), Photon's Fusion 2 documentation and the OTH-LAN mod's notes (ideas only, no code taken).
The measurements behind it are NetDiag 0.4.0's, the owner's sessions of 16 November (`~/Downloads/Latest (31).log`,
`(32).log`).

## What the measurements say

A guest is thrown about when the host falls behind, whatever the ping: in Asgard (125 ms of ping) the guest ran a
whole second ahead of the host, at Fusion's limit, its input reached the host every 0.23–0.29 s, and its car stepped in
92–100 % of the frames; in Grimly Ridge (515 ms) the guest ran 0.35–0.44 s ahead and its car never stepped. In Algeria
(300 ms) each new snapshot made the guest simulate ~24 ticks again in one frame, ~50 ms, three to five times a second,
and the car stepped in 10–21 % of the frames, corrections up to 9 m.

## Step 0, measured (17 November 2026)

NetDiag 0.4.1, `~/Downloads/Latest (33).log`: alone as the host in Algeria, Asgard and Grimly Ridge, then a guest in
someone else's session on each.

- As the host all smooth: 29.2–29.7 fps, 14–32 frames over 50 ms in 1.5–2 minutes, no car steps.
- As a guest: Grimly Ridge (ping 256 ms, 21 ticks ahead) 25.2 fps, 1 % low 13.3, 468 frames over 50 ms in 1:53;
  Asgard (175 ms, 15 ticks) 27.8 fps, 29 frames over 50 ms in 2:06; Algeria (255 ms, 24 ticks) 25.5 fps, 1 % low 13.3,
  600 frames over 50 ms in 2:19. The hosts kept up or were shaky (0.45–0.75 s ahead); none fell behind.
- The car hardly stepped: 0.2–0.7 % of the frames. The game's corrections, 157–514 a visit, are nearly all extrapolated
  (tick gap 0–6) and small (under 0.5 m for nine in ten); 3–10 a visit crossed the car's snap limits. The ones not
  extrapolated are the wrecks at rest, a few millimetres. Lever 1 has 3–10 jumps in two minutes to win while the host
  keeps up.
- What hurts a guest is the resimulation's cost: each snapshot simulates 8–16 ticks again (at most 19–37) in one frame,
  26–47 ms of Fusion, the frame 58–76 ms. A tick costs 2.1–2.4 ms: the physics 0.9–1.3 ms, the scripts (every car's
  Vehicle Physics Pro) 1.2–1.4 ms. The lower the ping, the fewer ticks: Asgard at 175 ms had a twentieth of the long
  frames.
- The input delay holds at its minimum, 5 ticks (100 ms): max(100 ms, round trip − 10 ticks).

## Step 1, measured (17 November 2026)

GuestLite 0.1.0 with NetDiag 0.4.1, `~/Downloads/Latest (34).log`: a guest in five sessions of others – Valley (431 ms of
ping), Grimly Ridge (176 ms), Algeria twice (143 and 262 ms) and Asgard (269 ms), 1:37 to 6:53 each.

- Every car farther than 150 m left the guest's simulation at once (Fusion's `SetIsSimulated` refused none) and was
  kinematic a pass later; NetDiag's census showed the far wrecks and players' cars not simulated, kinematic and asleep.
  The players' cars that came within 120 m (four times, in Algeria and Asgard) were simulated and dynamic at the next
  census. No car came back on its own; GuestLite cost 0.0 ms a frame (one pass at most 9 ms). No wreck came within
  120 m: a wreck put back for towing is not checked yet.
- A resimulated tick fell from 2.2–2.5 ms to 0.9–1.3 ms: the scripts from 1.25–1.59 to 0.41–0.57 ms a tick (about
  0.13 ms for each car taken out), the physics from 0.90–1.30 to 0.48–0.70 ms (the asleep kinematic bodies cost the
  physics nothing). In Algeria at step 0's ping (262 against 255 ms, 28.5 ticks ahead against 23.8) Fusion's part of a
  long frame fell from 46.8 to 23.7 ms, the long frame from 76 to 59 ms.
- What reaches the screen: frames over 50 ms in Algeria 600 in 2:19 → 19 in 6:46 (10 in 2:28 at 143 ms), in Grimly
  Ridge 468 in 1:53 → 16 in 1:56, in Asgard 29 in 2:06 → 54 in 6:53; 25.2–27.8 fps → 29.2–29.8, the 1 % low 13.3–20.4
  → 21.3–29.4. A guest's frames are now about a host's (the same log as the host: Algeria 15 frames over 50 ms in 7:42).
  The CPU's long frames, about 59 ms now, mostly stay off the screen (233 of them against 19 frames over 50 ms in
  Algeria's second visit); at 72–76 ms in step 0 nearly all of them reached it.
- What is left is the host's lag. In Algeria's second visit the car stepped in 466 frames of 10,594 (4.4 %), 328 of them
  in the 70 s when HostMeter called the host falling behind or shaky (the lead at Fusion's limit of a second, 25–46 % of
  the frames stepped, the car off by up to 9.8 m); with the host keeping up, 0–2 steps in ten seconds. In Asgard, with
  the other players' cars back in the simulation near the guest, the scripts cost 0.8–1.0 ms a tick again, as expected.
- Once, in Asgard (10:55:16 by the log's clock, the guest's car stopping near the other players), the game's
  `VehicleWinchSystem.FixedUpdateNetwork` threw a NullReferenceException 7 times within ten seconds. Not seen before,
  but the game's errors are logged only since step 0. GuestLite had put no car in or out in the 20 s before it (the
  censuses at 10:55:08 and 10:55:18 the same), and the winch has no answer to leaving or entering the simulation (no
  `SimulationExit` or `SimulationEnter` in `VehicleWinchSystem`; its rope code takes a kinematic winched body for a
  fixed anchor). The update reads the rope's Obi objects, the car's body and the winched body; which one was null the
  log does not say.

## What runs on a guest (from the code, corrected by step 0)

- Measured on 17 November (NetDiag 0.4.1, `Latest (33).log`), against what the reading of the code had said: a guest
  simulates every car of the session – its own, the other players' and the wrecks – each in the simulation
  (`NetworkObject.IsInSimulation`), with a dynamic, awake body and its Vehicle Physics Pro update every tick, the
  resimulated ones included. Only the small networked props are kinematic proxies (Fusion warns of each: `The
  NetworkRigidbody … is NOT simulated on the local client`). How the cars get into a guest's simulation was not found in
  the code (`SimulationBehaviourUpdater::InvokeFixedUpdateNetwork` checks the InSimulation flag, the wrecks are spawned
  with no input authority, and the game never calls `NetworkRunner.SetIsSimulated`); the measurement settles that they
  are in it. So Algeria's dearer tick is its wrecks: the simulation's scripts cost 1.59 ms a tick on a guest there with
  10 cars against 1.25–1.29 ms in Grimly Ridge and Asgard with 6, and 1.38 ms against 0.77–0.78 ms on the host (8 cars
  against 3), about 0.1 ms a car; the physics costs about the same everywhere, 0.9–1.5 ms a tick.
- Each tick, the first resimulated ones included: the own car's chain (`VehicleBase.FixedUpdateNetwork` – Vehicle
  Physics Pro's update and `SaveSnapshot`), one PhysX step of the whole scene (`RunnerSimulatePhysics3D.SimulatePrimaryScene`
  under `ClientPhysicsSimulation = SimulateAlways`), and Fusion's copying of every object's state.
- `SimulateForward` (physics on forward ticks only) leaves the own car at the old pose through a resimulation: it
  bounces and loses the steering (OTH-LAN tried it and went back). Not a way.

## The levers a guest has

1. **Smoothing of the own car's corrections** (the game's own addition to Fusion's `NetworkRigidbodyBase`):
   `CorrectionSmoothingTime` (0.1 s), `CorrectionSnapDistance` (2 m), `CorrectionSnapAngle` (30°), per car, read every
   frame. A correction under the snap distance and angle is drawn as an offset that fades over the smoothing time; a
   larger one is a teleport in one frame – the 9 m jumps. The physics always takes the correction at once; only the
   drawn car is smoothed. Client-only and safe. Helps when the host keeps up; little when it stalls.
2. **Input delay** (Fusion's time sync, set by the client itself): the client keeps a delay of
   max(MinimumInputDelay, round trip − MaxResimulations × tick) and recomputes it on every snapshot
   (`ClientTimeProvider.UpdateTargetInputDelay`, settings in `ClientTimeProvider._settings`). A tick more of delay is a
   tick less to simulate again on every snapshot (~2 ms in Algeria) and smaller corrections, for 20 ms more between a
   key and the car. It covers the round trip, not the jitter: in Algeria ~20 ticks of the jitter stay uncovered.
3. **The game's own correction log**: `NetworkRigidbodyBase.LogPredictionCorrections` (with a minimum distance and
   angle) writes each correction with its resimulated ticks, millimetres and degrees. It goes through `Debug.Log`, so
   no Fusion log level stands in its way. Read in the build of 31 October (`NetworkRigidbody`2.EvaluatePredictionCorrection`,
   called once per correction from `BeforeAllTicks` or `ApplyCorrectionSmoothing`): the addon compares the car's
   predicted pose with the snapshot's, carrying the prediction over the gap between their ticks by its velocity only
   when the gap is at most four ticks. Past that the line says `NOT EXTRAPOLATED`, is written whatever the minimum
   distance and angle, and the correction is never smoothed: the drawn car takes it in one frame. Below that, a
   correction over `CorrectionSnapDistance` or `CorrectionSnapAngle`, or with `CorrectionSmoothingTime` at 0, is not
   smoothed either. So lever 1 can act only on the corrections whose gap is four ticks or less; step 0 counts how many
   of a guest's corrections that is.
4. Not from the client: a host that falls behind (Asgard). HostMeter shows it; the cure is another host or hosting.

## Plan for a guest mod

0. Measure, change nothing – done 17 November 2026 (NetDiag 0.4.1, "Step 0, measured" above). It overturned the plan's
   premise: a guest simulates every car, the wrecks too; the car steps little while the host keeps up; the
   resimulation's cost is what hurts. The order after it:
1. Far cars out of the guest's simulation: each wreck and other player's car more than ~150 m from the own car taken out
   with `NetworkRunner.SetIsSimulated(object, false)` and its body made kinematic (drawn from the snapshots like any
   proxy), put back before the own car comes near (a wreck to tow, a car to winch). Expect in Algeria 10 → 1–3 cars
   simulated, the scripts of a tick 1.6 → ~0.9 ms, ~14 ms less in a long frame there and ~6 ms in Canada, maybe less
   physics too. Check with NetDiag: the census, the ticks line, the frames over 50 ms; the owner tows a wreck.
   Read in the code (build of 31 October): `NetworkRunner.SetIsSimulated` refuses only in Shared mode; the change clears
   or sets the object's InSimulation flag (`ObjectIsSimulatedChanged`) and tells its `ISimulationExit` or
   `ISimulationEnter` behaviours; ``NetworkRigidbody`2`` answers the exit by making its body kinematic and has no answer
   to the enter, so whoever puts a car back gives its body back its dynamics; otherwise the flag is set only at spawn
   (`SimulationBehaviourUpdater.AddObject`). Built as GuestLite 0.1.0 (17 November 2026): every 0.5 s on a guest, out
   beyond 150 m, back within 120 m, the wrecks and the players' cars (`PlayersCarsToo`), all back if this game takes the
   session over. Played the same day ("Step 1, measured" above): the tick halved, a guest's frames are a host's.
   GuestLite 0.1.1 logs each car out and back, with its winch's state, and the car's state a pass after it came back.
   Played the same day (`~/Downloads/Latest (35).log`, Algeria, 14 minutes as a guest): a wreck back at 119 m was
   dynamic a pass later, then winched and towed about 500 m for 3.5 minutes with no error (the host then took it away and
   spawned another wreck near where it had stood, which GuestLite took out at 527 m and put back at 118 m, dynamic too).
   The winch's NullReferenceException came 3 times as the guest first put the winch out, with only the guest's own car in
   the simulation and GuestLite idle for 2:44: the game's own error, not this mod's. The winch makes its rope in `Render`
   (change detection, `ClientOnWinchStateChanged` → `CreateObiRopeGameObject`), which Fusion runs for a car out of the
   simulation too: taking a car out leaves its rope to the game.
2. Input delay, A against B – left out after step 1: a resimulated tick costs ~1 ms now, so a tick more of delay saves
   ~1 ms of a long frame that, at about 59 ms, mostly stays off the screen anyway, for 20 ms more between a key and the
   car. Back on the list only if the long frames reach the screen again.
3. Smoothing of the own car's corrections: snap distance 2 → 10 m, angle 30 → 90°, smoothing 0.1 → 0.2 s. Only the
   extrapolated corrections (tick gap at most 4); the rest the game never smooths. In Algeria's second visit of step 1:
   5 extrapolated corrections over the snap limits in 6:46, against 10 not extrapolated over 0.5 m that it cannot reach.
4. A drawing-only bridge over a host's stall (the car drawn on from its last motion for a few hundred milliseconds).
   After step 1 this is most of what a guest still sees: 328 of the 466 stepped frames in Algeria's second visit came in
   the 70 s of a host falling behind. Read in the code (build of 31 October): `Simulation.CalculateForwardTicks` runs
   the client's ticks up to the time provider's target but never past `LatestServerTick` plus the runtime config's tick
   rate – a second, in the code, not a setting; raising it would mean patching Fusion's core, whose buffers are sized
   around it. At the limit no tick runs, so the predicted car stands, and the missed ticks run at once when the state
   comes. `NetworkRigidbody`2.Render` draws the interpolated pose plus `_correctionOffsetPosition` and
   `_correctionOffsetRotation` (`ApplyCorrectionSmoothing`: first multiplied by exp(−deltaTime / `CorrectionSmoothingTime`),
   then added; the offset is drawn only for a predicted object without state authority, and only if the smoothing time
   is over 0); `EvaluatePredictionCorrection` adds a smoothed correction to that offset and resets it to zero for one it
   does not smooth. Fusion's default updater (`NetworkRunnerUpdaterDefault`) runs its simulation before Unity's
   `ScriptRunBehaviourUpdate` and its render after it. Built as GuestLite 0.2.0 (17 November 2026), on by default, not
   played yet: in `Update`, when the car this player drives is at the limit and moving at 1.5 m/s or more, the offset is
   written so that after the render's fade the car is drawn carried on by its velocity turning with its angular
   velocity, for up to `BridgeMaxSeconds` (0.5 s), the game's own offset of that moment fading on under it; when a tick
   runs again, the car is drawn from where it was carried to and eased to the game's car (time constant 0.15 s), the
   game's own new corrections added in. Check: `the bridge works: …` in the log; NetDiag's stepped frames in a session
   with a lagging host against Algeria's second visit of step 1; the stalls' lengths in GuestLite's summary. Played the
   same day (`~/Downloads/Latest (36).log`, six visits as a guest): `the bridge works: … 0.71 m of 0.71 m`, the offset
   found at 0x134 and 0x140 as read; the hosts kept up (HostMeter never red), so in 18 minutes in Algeria it drew over
   only 8 stalls, all of 0.1 s or less, the car 8 cm from the game's on average when Fusion went on, at most 14 cm. Its
   first stall cost one frame of 135 ms (GuestLite's update 94 ms in one call, the bridge's code compiled on its first
   run): GuestLite 0.2.1 compiles it ahead while the game joins a session. Not met yet: a host falling behind for
   seconds, the bridge's real case.
5. The dangling parts (the owner, 18 November 2026: an antenna that swings in jerks as a guest, and likely mud flaps,
   pans and the like). The game's prefabs (`game/probe/prefab_Car_*.txt`) hang them as Rigidbodies on joints under the
   car, none networked: `AntennaRoot/AntennaBone` (ConfigurableJoint), `MudflapRoot/MudflapBone` and its `.001`
   (HingeJoint, a chain of two), `WhipLightRoot/WhipLightBone`, `ShackleRoot/ShackleBone`, `RopeRoot/RopeBoneL`/`R`
   (CharacterJoint), `Rear/Pan`, `CampingLantern/Lantern`, `ToilerSeatArmature/SeatBone`. Under `SimulateAlways` a
   guest's resimulation steps the whole scene and puts back only the networked bodies, so these get the resimulated
   ticks on top of the forward ones: 1.7 forward and 2.4–4.4 resimulated a frame on 17 November (`Latest (36).log`),
   3.15 in step 0's Algeria before any of this mod – not new, only seen once the frames were smooth. A host never
   resimulates (`Latest (37).log`, alone: 0). Built as GuestLite 0.3.0 (18 November 2026), on by default
   (`DanglingParts`), not played yet: every 0.5 s the cars in this game's simulation are looked through for such bodies
   (active, not kinematic, on a joint, of no networked object of their own; again every 10 s); after Fusion's ticks of
   every frame each part's pose, velocity and angular velocity relative to its car's body are kept; a Harmony prefix on
   `RunnerSimulatePhysics3D.SimulatePrimaryScene` notes the resimulated ticks (`NetworkRunner.IsResimulation`) and, before
   the first forward tick after them, puts each part back where it was kept relative to where its car is now (its
   transform and its body), swinging as it was; a resimulation with no forward tick after it is put back after the
   frame's ticks. Check: the parts named in the log, `first resimulation with the dangling parts put back`, and the
   owner's eye on an antenna and the mud flaps as a guest. Played 18 November 2026 (`~/Downloads/Latest (39).log`, four
   visits as a guest, 58 minutes): 9 parts on the driven Protector (`MudflapBone x4, MudflapBone.001 x4, AntennaBone`),
   up to 33 on 3 cars; put back after 27 537 resimulations in all, about 8 a second; the resimulations had carried them
   1–2 cm off on average, 7–10 cm at most, once 90 cm. The owner: the antenna swings right. GuestLite's update cost
   about 0.1 ms a frame with it.

OTH-LAN's notes say a client simulates every car, and step 0 agrees. Fusion's warning `NetworkRigidbody … is NOT
simulated on the local client` comes 5–7 times a visit, as many times as there are networked props found not simulated.

## Review of 20 November 2026 and GuestLite 0.3.1

A code review of 0.3.0: ten readers, each finding checked again by another, the game's native code read where a finding
hung on it (build of 31 October). What it found, most serious first, and what 0.3.1 does about it. 0.3.1 builds and its
bridge was run against a model of Fusion's ticks (at the end); it has not been played.

What the game's code says, as read in the disassembly for the review:

- `NetworkRunner.SetIsSimulated` flips the flag at once and returns true in Host mode, also when nothing changes; it is
  false only for a null or unknown object. Otherwise the flag is set only at spawn: neither entering the area of interest
  nor a change of input authority touches it. So "a car Fusion puts back on its own" does not happen.
- For a car in the simulation `NetworkRigidbody.CopyToEngine` sets the body's kinematic flag from the host's state on
  every snapshot, after the prediction reset. A body would not "stay kinematic" after its return, as step 1 feared: it is
  dynamic from the next snapshot. `SpawnController.RPC_FreezeCarPhysics` freezes a car through that flag.
- `Simulation.Update` resets and resimulates a snapshot only in a frame that also runs a forward tick, and that
  snapshot's correction is evaluated before the scripts' `Update` (`BeforeAllTicks` of the forward pass). A frame without
  a tick has no resimulation.
- `Simulation.CalculateForwardTicks` stops exactly at `LatestServerTick + TickRate` (NetDiag's lead never passed 50).
  `LocalAlpha` is clamped to 1: a predicted car is drawn a tick behind its simulation, state(T−1) + alpha · (state(T) −
  state(T−1)), and goes on being drawn for up to a tick after the last tick ran.
- `EvaluatePredictionCorrection` adds a smoothed correction to both offsets, position and rotation, and resets both to
  zero when it does not smooth one or when the sum passes the snap limits (2 m, 30°). `ApplyCorrectionSmoothing` fades
  with `Time.deltaTime`: position times k, rotation `Slerp(identity, offset, k)`, drawn as `offset * rotation`.
- `HUDManager.carTransform` is written only by `SetupCarRelatedHUD`: null before the first car and between a car change
  or respawn and the new car, not in menus.
- `VehicleWinchSystem.FixedUpdateNetwork` takes a kinematic winched body for a fixed anchor, and reads the rope's Obi
  references that `Render` creates: the NullReferenceException of step 1 comes on the ticks before the first `Render`
  after attaching – the game's own.

The findings and 0.3.1:

1. The bridge's return divided each correction it took in by exp(−t/0.15), with t never reset while the return lasted.
   Corrections of 5 cm every 0.2 s keep a return alive, and after about 14 s the factor underflows and Infinity went into
   the game's offset (three float32 traces agree; nothing of it in the logs of 17–18 November). 0.3.1: the return is what
   stands in the game's offset, eased by exp(−dt/0.15) each frame – no division; a write that is not finite is refused.
2. The bridge's self-check compared the drawn movement with |v|·dt. It failed on an offset the game had left at the
   stall's start (0.3–1 m at 3 m/s), on frames held past `BridgeMaxSeconds` (when lowered) and above 100 fps, and one
   failure switched the bridge off for the visit. 0.3.1: drawn movement against commanded movement, only in frames in
   which the game's own drawing stood still; two failures.
3. A game update that takes away a name `Far.Tick` or `Bridge.Update` uses makes .NET throw at the call, outside the
   method's own try, on every frame (tested), and MelonLoader logs each one in full. 0.3.1: a guard for each part in
   `Mod.cs`; such a part is off for the run with one line.
4. The return overwrote the game's rotation corrections (34 in one visit of 18 November) and lost position ones when the
   game had reset its offset. 0.3.1: both offsets are read back; a reset is recognised and the return goes on from what
   it drew.
5. Far: one try around the pass, a 5 s back-off, the error count never reset on joining, no way back to the game's own
   behaviour. 0.3.1: a try for each car; three failing passes in a row put every car back and switch the part off; the
   count is per visit.
6. The Harmony prefix on the physics step (about 170 calls a second on a guest, 50 when hosting) was in from the game's
   start, against this project's own rule on patches of methods called every tick. HarmonyX cannot take a detour off an
   IL2CPP method again (`Il2CppDetourMethodPatcher.DetourTo` always makes a new one), so 0.3.1 puts it in on the first
   visit as a guest that has the dangling parts on. Left for a wave of its own: `Simulation.Client`'s
   `ResetPredictedObjectsToLatestServerState` and `RunClientSideResimulationLoop` (both called directly, on clients
   only) would take a hook twice a snapshot instead of once a step – not tried in play.
7. `BackWithin` of zero or less kept every taken-out car out. 0.3.1 holds `OutBeyond` to 50 m and more, `BackWithin` to
   40 m … `OutBeyond` − 10, `BridgeMaxSeconds` to 0.05 … 2 s, and prints the values in use.
8. A car that appears beside the player – 7 of the 17 returns in the logs came at 5–81 m, players back from the garage –
   is a still body until the next pass, up to 0.5 s. Not changed: the owner, 20 November, has not been bothered at the
   120–150 m edge, and the game's cars do not pass about 40 km/h.
9. A new car's first search came before the game had fitted its parts, the next one 10 s later (2 visits of 4 on 18
   November). 0.3.1: a car without parts is searched every second, and only among the active bodies.
10. Static `MelonLogger` calls made MelonLoader search the call stack for the mod on every line, and the lines written
    straight from `Bridge.Update`, `Bridge.LateUpdate` and `Far.Tick` lost their `[GuestLite]` (9 of 9). 0.3.1: the mod's
    own logger.
11. `tick − latest >= rate − 1` began a bridge a tick early – above 50 fps in an ordinary frame without a tick (1.2
    episodes a stall at 60 fps, 2 at 144) – and the bridge added v·dt on top of the tail of the game's interpolation, up
    to a tick of travel ahead. 0.3.1: `>= rate`, and the bridge's clock starts where that tail ends, (1 − the alpha of
    the last frame with a tick) / rate after the stall began.
12. The distance is from this player's car only: another player's simulated car can push or winch a taken-out wreck
    (120–150 m away, or anywhere with `PlayersCarsToo = false`); on this screen it pulls at a fixed anchor until the next
    snapshot. Not changed (as 8).
13. A moving car jumps by its speed times 0.5–0.85 s as it crosses the 150 m or the 120 m line (drawn in snapshot time
    out of the simulation, at the predicted tick in it). Not changed (as 8).
14. Dead state: the count of cars "put back by Fusion", the refusals, the memory of the kinematic state, the put-back
    when this game takes a session over (a runner keeps its role; migration starts a new one). 0.3.1 removes them; the
    game's flag is the record. Kept as nets, though dead by the reading of 31 October: the put-back of the parts after a
    resimulation without a forward tick, and the count of corrections pending in a bridged frame.
15. The README said more than the code did (the takeover, "three returns", "each car out and back" in the log, an
    average that was the mean of each resimulation's farthest part). Put right.

Refuted in the review: a car left out of the simulation for good (no way to it in the game), and a one-frame flicker of
the bridged car above 50 fps (no resimulation without a forward tick).

The model for the bridge (one dimension, constant speed, Fusion's ticks and limit, alpha, the fade): one bridged stall
for each real one at 30, 60, 144 and 240 fps; the car drawn at exactly its speed from the first bridged frame; the
residual at a perfect resume 0 at 60 fps and more, −0.13 … 0 m at 30 fps and 10 m/s (the limit can cut a frame's second
tick: the bridge then starts a frame late, at most 13 ms of travel); the self-check's ratio 1.00 with ±0.3 … 1 m in the
offset, with `BridgeMaxSeconds` of 0.05–0.3 and at 144–240 fps; a return under corrections of 5 cm every 0.2 s for 100 s
never above 0.31 m and over 70 ms after the last one.

To check in play: the join line's distances; `the hook on Fusion's physics step is in` on the first visit as a guest and
not before; `dangling parts on` within a second or two of the car; `the bridge works` and the stalls' summary with a
lagging host; no line of the mod without `[GuestLite]`; the leaving summaries.

## Play test of 21 November 2026 and GuestLite 0.4.0

GuestLite 0.3.1 with HostMeter, `~/Downloads/Latest (49).log`: a guest for 17:02 in one session (ping 150–447 ms; the host
kept up for 16:03 and was shaky for 0:24, its lag at most 0.63 s, this game up to Fusion's whole second ahead). No
NetDiag, so no frame times. The same day's `Latest (48).log` is a game alone: GuestLite loaded and put no hook in.

- What 0.3.1 was to show, it showed: the joining line's 150 and 120 m; `the hook on Fusion's physics step is in` once,
  4 s after joining; the driven car's parts 0.7 s after the car (11: `ShackleBone x2, MudflapBone x4, MudflapBone.001 x4,
  AntennaBone`); `the bridge works: … 0.31 m of 0.31 m`; every line under `[GuestLite]`; 64 methods compiled ahead in
  85 ms; no error, no refusal, no record put right, no reset of the offset, no number that is not finite.
- Far: 8 of 8 other cars out on the first pass (7 wrecks and the host's car, the nearest at 1141 m); 13 taken out and 6
  back in all, out at 151–154 m and back at 117–119 m, once back at 38 m (the host appeared beside the guest).
- The bridge: 16 stalls drawn over (6 under 0.1 s, 9 of 0.1–0.25 s, one of 0.40 s), 3 more left alone under 5 km/h; 14 of
  the game's corrections taken into a return. The car was 0.23 m from the game's on average when Fusion went on: about
  7 cm in 15 stalls and 2.58 m in the one of 0.40 s. That one is most likely the host itself pausing: the game's car then
  does not catch up, and the car that was drawn on slides back. To tell, the log needs the speed and the ticks run at the
  resume (not there yet).
- The dangling parts: put back after 3823 resimulations (3.7 a second), up to 16 parts on 2 cars, the farthest part 1 cm
  off on average, 19 cm at most.

The owner: all in all smooth, but at moments the host's car lagged and jerked. Two things of this mod's making, both in
the log, both only on the guest's screen:

- The bridge drew only the guest's car on. The host's car was in the guest's simulation (within 150 m) at 15 of the 16
  stalls: it stood through each and then jumped, and with the guest's car and camera moving on it fell back and snapped
  forward. Before the bridge everything stood and jumped together, which looked like a hitch of the whole picture.
- The host's car left the simulation four times at 151–154 m and came back four times at 117–119 m, three of the changes
  within a minute and a half: each one a jump along its path by its speed times the 0.7–0.9 s between the snapshots' time
  and the predicted tick.

GuestLite 0.4.0 (21 November 2026, not played):

- `Neighbours.cs`: every other car in this game's simulation is drawn on through a stall by its own velocity and eased
  back, with Bridge's clock (a stall is the same for all the cars), its lead, its limit and its return, each through its
  own NetworkRigidbody's correction offset. It is stepped from `Bridge.Step`, so it works while this player drives; when
  no car is driven it lets go (`Quiet`). `BridgeOthers` switches it off.
- The other players' cars leave beyond `PlayersOutBeyond` (400 m) and come back within `PlayersBackWithin` (300 m); the
  wrecks keep `OutBeyond` and `BackWithin`. A player's car within 300–400 m now costs its simulation (about 0.13 ms a
  resimulated tick, as measured on 17 November), and can meet a wreck that is out; the README says so.
- Thought of and left for later: taking a car out by whether the camera sees it. It would only matter for the players'
  cars (a wreck stands, in or out), needs the cars near kept in whatever the camera does, and changes a car over at the
  screen's edge.

A second reading of 0.3.1 (21 November) agreed with the log and asked for: a line for each bridged stall that ends far
from the game's car; a check of the correction offset's field type before writing; the mod's own time in the summary; a
car that cannot be read three passes in a row put back alone, not counted towards the switch-off; a narrower test for
the dangling parts (the joint's other body on the same car). None of these is in 0.4.0.

To check in play: the joining line's two pairs of distances; `the bridge draws the other cars on too` and its summary on
leaving; the host's car beside the guest through a stall; no change-over of a player's car nearer than 300 m.

## Play tests of GuestLite 0.4.0 (21 and 22 November 2026)

Two sessions with the same build (SHA-256 `2DF9E1F1…BEC356` in both logs), the two players changing places.

**21 November, another player as the owner's guest** (`26-11-21_14-1-54.log`, 43:17, 25 mods, no HostMeter or NetDiag):

- No error, 81 lines, all under `[GuestLite]`; 81 methods compiled ahead in 29 ms; the joining line with both pairs of
  distances; the hook in 2.5 s after joining; `the bridge works: … 0.32 m of 0.32 m`; `the bridge draws the other cars
  on too: first 'Car_Protector(Clone)' at 6 km/h`.
- The bridge: 200 stalls drawn over (188 under 0.1 s, 10 of 0.1–0.25 s, 2 of 0.25–0.5 s, the longest 0.43 s), 481 more
  left alone under 5 km/h (the log does not say when), 18 corrections taken into a return. 196 of the 200 came in the
  first 40 s of driving: 111 in the 10 s after the first, 85 in the next half minute, then 4 in 41 minutes. The guest's
  game stood at Fusion's limit of a second ahead of the host through those 40 s. The log cannot say why (the host not
  keeping up after the join, or the connection): HostMeter writes only on a guest, and this guest had none. A join does
  not do it by itself: neither of the owner's own joins (logs 49 and 53) shows it.
- When Fusion went on, the car was 0.14 m from the game's on average, and at most 1.32 m in the first half minute and
  1.19 m in the second. An average like that over stalls this short reads as a lead that stays, each stall adding more
  than the return took off: the game's car came on by less than was drawn, as with a host whose time runs slow or
  snapshots late in a row. The largest are the case of 2.58 m again – the host paused, the game's car did not catch up,
  the drawn car came back: for 1.32 m at about 11 km/h that is some 0.4 m backwards in 0.16 s (reckoned from the
  return's 0.15 s, not read in the log).
- The other cars: the host's car drawn on in 17 stalls (in the others it stood or went under 5 km/h), 0.18 m from the
  game's on average when Fusion went on, at most 1.29 m.
- Far: 19 taken out (7 wrecks, 12 times the host's car), 10 back, the counters matching the lines. Each of the ten
  returns of the host's car was at 5–15 m, right after the distance between the two cars had jumped to 0.5–2.7 km and
  back within seconds (out at 560–2658 m): the game carrying a car – twice just before the guest's visit to the
  mechanic, once after the host's car respawned, the rest unexplained by the log. Each return was confirmed a pass
  later (`in the simulation yes, kinematic no`). No car crossed 300–400 m while driving.
- The dangling parts: 23634 resimulations (9.1 a second), up to 25 parts on 2 cars, 2 cm off on average, 99 cm at most.

**22 November, the owner as that player's guest** (`Latest (53).log`, 131:01, with HostMeter; `PlayersCarsToo = false`
left from an earlier try, so the joining line says `the other players' cars never`):

- No error of the mod. HostMeter: the host kept up for 126:07 and was shaky for 0:23, its lag at most 0.57 s; ping
  150–945 ms.
- The bridge: one stall in 131 minutes (0.24 s at 8 km/h, the car 0.17 m from the game's), 12 left alone under 5 km/h,
  `the bridge works: … 0.34 m of 0.34 m`; 43 of the game's corrections taken into that one return. No other car was
  drawn on in it.
- Far: 3 wrecks out, none back; no player's car out, as set.
- The dangling parts: 89384 resimulations (11.4 a second), up to 30 parts on 2 cars. The summary says 4 cm off on
  average and 237075 cm at most. That is one sample: between a keep and a put the game carried a car 2370.75 m at once,
  `Put` found its parts that far from their place on it and put them there, as it should. The line counts it as
  "carried off"; it is 2.7 cm of the 4. To do: leave such a sample out of the average and count it apart.
- The log's two errors are the game's `VehicleCustomizationController.RefreshMountedUpgrades` throwing a
  NullReferenceException (13:17:03, twice, while the host changed cars at the mechanic), seen through another mod's
  hook on that method: not this mod's.

What the two sessions leave open: a player's car changing over at 300–400 m while driving has not been watched; the
return after a host's pause still draws the car backwards (a return that never goes back faster than the game's car
comes on would turn that into a slowing down); the parts' summary after a car is carried far.
