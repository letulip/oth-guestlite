# GuestLite – smoother co-op for a guest in Over the Hill

A MelonLoader mod for Over the Hill. It changes only the game of a player who joins someone else's co-op session:
nothing goes over the network or into the save, the host and the other players see no change, and it can be taken out
at any time. When you host or play alone it does nothing: its one hook into the game is put in only on your first
visit as a guest.

This repository holds its source for review. The mod is on Nexus Mods as "GuestLite (Smoother Co-op as a Guest)", first
released as 0.3.0. The source here is 0.4.0 (see Changes at the end): 0.3.1, the fixes of a code review of 20 November
2026, and on top of it the bridge for the other cars and the players' cars' own distances. It was played on 21 and 22
November 2026 in two sessions, by two players, with no error; one thing of it has not been watched in play yet (see
Measured).

## Why a guest lags

Over the Hill runs its co-op on Photon Fusion 2 in Host mode, 50 ticks a second. A guest's game simulates every car of
the session – its own, the other players' and the wrecks – and on every snapshot from the host it simulates them all
again over the ticks it runs ahead (8–16 ticks a snapshot at 175–256 ms of ping, 2.1–2.4 ms a tick, about 0.1 ms of it
a car). In Algeria, with 10 cars, 7 of them wrecks, that made frames of 58–76 ms. The host never resimulates – the main
reason the same map can run smoothly for the host and lag for its guests.

## What it does

Three parts, each with its own switch, all on by default.

**Far cars out of the simulation** (`Far.cs`). Every 0.5 s on a guest, each wreck farther than 150 m from this player's
car, and each other player's car farther than 400 m, is taken out of this game's simulation with Fusion's own switch for
a client in Host mode,
`NetworkRunner.SetIsSimulated(object, false)`. Fusion's `NetworkRigidbody` then makes its body kinematic and draws it
from the host's snapshots, as it draws any proxy. Within 120 m (300 m for a player's car) it is put back and its body
made dynamic again (the
game sets that flag from the host's state on the next snapshot anyway), before this player's car can drive up to it,
tow it or winch it. On every pass the game's own flag is taken as the truth and the mod's record put right where it
differs. A car that cannot be read is skipped for that pass; after three passes failing in a row every car goes back and
this part is off for the rest of the visit. The players' cars have the larger distances because a moving car jumps
along its path as it changes over – out of the simulation it is drawn in the time of the host's snapshots, in it at this
game's predicted tick – and at 300–400 m that is not seen.

**The bridge over a host's stall** (`Bridge.cs`). Fusion never runs a guest more than a second of ticks past the host's
latest state (`Simulation.CalculateForwardTicks`: the host's tick plus the tick rate, in the code, not a setting). When
a host falls behind, the guest reaches that limit and runs no tick: the car stands on the screen, then jumps when the
host's state comes. From the moment the game's own drawing of its last tick runs out, the bridge draws the car on as it
went – its velocity, turning with its angular velocity – for up to half a second, then holds it; when Fusion goes on,
the car is drawn from there and eased to the game's car (a time constant of 0.15 s). The return takes the game's own
corrections in, position and rotation, and goes on from what it drew when the game resets its offset. It only draws: it writes the game's own correction offset, the one
`NetworkRigidbody.Render` fades its corrections with (`_correctionOffsetPosition`, `_correctionOffsetRotation`, found by
name through il2cpp). Fusion simulates before the scripts' `Update` and draws after it, so the offset is drawn the same
frame; the bridge checks that order and stays off, saying why, if it is not so. It also checks that the game draws what
it wrote – the movement on the screen against the movement it commanded – and turns itself off for the visit if that
fails twice. Since 0.4.0 the other cars this game simulates are drawn on through a stall the same way, each by its own
velocity (`Neighbours.cs`): with only the driven car carried on, a car driving beside it stood, fell back and then
snapped forward.

**The dangling parts** (`Dangling.cs`). Antennas, mud flaps, whip lights, shackles, ropes, a hanging pan, a lantern:
each is its own Rigidbody on a joint under the car, not networked, so every game swings its own. A guest's resimulation
steps the whole scene's physics and puts back only the networked bodies, so these parts get the resimulated steps on
top and swing two to three and a half times too fast, in jerks at every snapshot. GuestLite keeps each part's pose,
velocity and angular velocity relative to its car after Fusion's ticks of every frame, and before the first forward tick
after a resimulation (a Harmony prefix on `RunnerSimulatePhysics3D.SimulatePrimaryScene`) puts it back there relative
to where its car is now. Only the parts of the cars in this game's simulation are touched, never the cars themselves. A
car without parts is looked through again every second (the game fits a spawned car's parts a moment after the car is
there), one with parts every 10 s. The hook goes in on the first visit as a guest that has the parts on, not when the
game starts.

## Measured

On the author's PC, as a guest in other people's sessions, with two diagnostic mods (NetDiag, HostMeter) that are not
published:

- Far cars out (0.1.0, 17 November 2026, five visits): a resimulated tick 2.2–2.5 ms → 0.9–1.3 ms. In Algeria at the
  same ping, frames over 50 ms went from 600 in 2:19 to 19 in 6:46, 25.5 → 29.7 fps – about what the host has.
- The bridge (0.3.0, 18 November 2026): in Algeria it drew over 26 stalls, 21 of them 0.1–0.25 s, the longest 0.40 s;
  when Fusion went on, the car was 12 cm from the game's on average.
- The dangling parts (0.3.0, 18 November 2026, four visits, 58 minutes): 9 parts on the driven car, up to 33 on 3 cars,
  put back after about 8 resimulations a second, which had carried the farthest part 1–2 cm off on average. GuestLite's
  update cost about 0.1 ms a frame; the hook on the physics step is not in that figure and was not measured.
- 0.3.1, played 21 November 2026 (17 minutes as a guest, ping 150–447 ms, no error of the mod): the bridge drew over 16
  stalls, 15 of them under 0.25 s and the longest 0.40 s; its self-check read 0.31 m drawn of 0.31 m written; 14 of the
  game's corrections were taken into a return. The car was about 7 cm from the game's when Fusion went on, but for one
  stall that left it 2.58 m off (see below). A new car's parts were found 0.7 s after the car; 13 cars went out and 6
  came back with no refusal; every line of the log carried `[GuestLite]`.
- Against a model of Fusion's ticks and drawing, the bridge of 0.3.1 gives one bridged stall for each real one at 30 to
  240 fps (0.3.0: 1.2 at 60 fps, 2 at 144) and draws the car at its own speed from the first bridged frame (0.3.0: up to
  twice that). At 30 fps the car can be up to 13 ms of travel behind, about 15 cm at 40 km/h: the limit can cut a
  frame's second tick, and the bridge then starts a frame late.
- 0.4.0, played twice with no error of the mod, the same build in both: on 21 November 2026 by another player as the
  author's guest (43 minutes), on 22 November by the author as that player's guest (131 minutes, ping 150–945 ms, the
  host keeping up for 126 of them).
  - The first session's first 40 seconds of driving held 196 of its 200 bridged stalls (188 of all under 0.1 s, the
    longest 0.43 s): the guest's game stood at Fusion's limit of a second ahead of the host. When Fusion went on, the
    car was 0.14 m from the game's on average and 1.32 m at most. The host's car was drawn on in 17 stalls, 0.18 m from
    the game's on average, 1.29 m at most. Why that first minute was so, the log does not say (that game had no
    HostMeter); the other 41 minutes had four stalls.
  - The second session had one stall in 131 minutes (0.24 s, the car 0.17 m off), and no other car was drawn on in it.
  - Far cars: 19 out and 10 back in the first session, 3 wrecks out in the second; each return was confirmed a pass
    later (in the simulation, not kinematic). All ten returns of the host's car came at 5–15 m, right after the distance
    between the two cars had jumped to 0.5–2.7 km and back within seconds: the game carrying a car, around a visit to
    the mechanic or a respawn where the log shows a cause. No player's car crossed 300–400 m while driving: in the first
    session the two stayed together, the second ran with `PlayersCarsToo = false`. So the new distances have been
    played, but the change-over at them has not been watched.
  - The dangling parts: put back after 9–11 resimulations a second, up to 30 parts on 2 cars, 1–2 cm off on average. The
    second session's summary says 4 cm on average and 2370.75 m at most: once the game carried a car that far between
    two frames, the mod found its parts that far from their place on it and put them there. The line counts that as
    "carried off" – a flaw of the line, not of the parts.

## What it cannot do

- A slow host or a bad connection stays slow. The bridge covers a host's stall for half a second at most; a stall of
  seconds stays a stall past that.
- A car that hit something while Fusion waited is drawn through it, then eased back.
- The distance is measured from your car only. Another player's car that is still simulated here (up to 300–400 m away
  since 0.4.0) can push or winch a wreck that is taken out (farther than 120–150 m from you): on your screen that car
  pulls at a fixed point until the next snapshot puts it right. Only your screen; the host sees it as it is.
- A moving car jumps along its path as it changes over: a car taken out is drawn where the host's snapshots have it,
  half a second and more behind where this game would predict it – 5 to 9 m at 40 km/h. Since 0.4.0 another player's
  car changes over 300 to 400 m away, where that is not seen; in 0.3.x it did so at 120 to 150 m, in view.
- When the host itself pauses, the game's car does not catch up afterwards, and the car the bridge drew on slides back:
  one stall of the play test of 0.3.1 left it 2.58 m ahead, and in the first session of 0.4.0 it was up to 1.32 m ahead
  (the host's car up to 1.29 m).
- The bridge for the other cars works while you drive, and relies on the driven car's self-check.
- A car that appears right beside you (a player back from the garage) is a still body until the next pass, for up to
  half a second.
- Not met yet in play: another player's car crossing 300–400 m while driving (the change-over there has not been
  watched), a host falling behind for seconds (the bridge's real case), and another player's car on a winch while it is
  taken out or put back.
- The winch's `NullReferenceException` in `VehicleWinchSystem.FixedUpdateNetwork` is the game's own error: it came with
  only the guest's own car in the simulation and GuestLite idle.

## Files

- `src/GuestLite/Mod.cs` – the MelonLoader entry: the settings, the frame hooks (`OnUpdate`: Far, Bridge, Dangling;
  `OnLateUpdate`: Bridge), a guard for each part, and the one Harmony hook, put in on the first visit as a guest.
- `src/GuestLite/Far.cs` – finds the runner and the cars on a guest, takes the far ones out and puts them back, logs
  each, and hands the cars in the simulation to the bridge and the dangling parts.
- `src/GuestLite/Bridge.cs` – detects a stall at Fusion's limit and draws the car on through its correction offset;
  the frame-order check, the self-check and the warm-up that compiles its code while the game joins a session.
- `src/GuestLite/Neighbours.cs` – the same bridge for the other cars this game simulates, on Bridge's clock and math.
- `src/GuestLite/Dangling.cs` – finds the jointed, non-networked bodies under the simulated cars, keeps their state
  relative to the car and puts it back after a resimulation.
- `docs/guest-netcode.md` – the working log behind the code: what the game's code and Fusion do, what was measured,
  why each step. "The owner" there is the mod's author, and the logs it names are the author's MelonLoader logs.

## Worth a reviewer's look

- Private fields read by name through il2cpp (`il2cpp_class_get_field_from_name`, `il2cpp_field_get_offset`) and written
  by offset (`Bridge.cs`). The bridge stays off if a field is not found.
- `SetIsSimulated` on objects this game does not own, and the body's dynamics given back on return (`Far.cs`): Fusion's
  `NetworkRigidbody` answers the exit by making the body kinematic but has no answer to the enter; the game sets the
  flag from the host's state on the next snapshot.
- The Harmony prefix runs before every physics step, the resimulated ones included – about 170 calls a second on a
  guest – so it must stay cheap (`Dangling.cs`). It is put in on the first visit as a guest; HarmonyX cannot take a
  detour off an IL2CPP method again.
- A car taken out with its winch attached: the winch makes its rope in `Render`, which Fusion runs for an object out of
  the simulation too.
- What a review of 20 November 2026 found, and what 0.3.1 does about it: the last section of `docs/guest-netcode.md`.

## Settings

`UserData/MelonPreferences.cfg`, section `[GuestLite]`:

| Setting | Default | What it does |
|---|---|---|
| `FarCarsOut` | true | Far cars leave this game's simulation; false keeps the game's way |
| `PlayersCarsToo` | true | The other players' far cars leave as well as the wrecks, at their own distances; false takes only the wrecks out |
| `OutBeyond` | 150 | Metres from this player's car beyond which a wreck leaves the simulation (no less than 50) |
| `BackWithin` | 120 | Metres within which it comes back (no less than 40, at least 10 below `OutBeyond`) |
| `PlayersOutBeyond` | 400 | The same for another player's car: farther, so that its jump as it changes over is not seen |
| `PlayersBackWithin` | 300 | Metres within which another player's car comes back (no less than 40, at least 10 below `PlayersOutBeyond`) |
| `BridgeStalls` | true | The bridge over a host's stall; false leaves the car standing, then jumping |
| `BridgeMaxSeconds` | 0.5 | Seconds the bridge draws the car on at most (0.05 to 2) |
| `BridgeOthers` | true | The other simulated cars are drawn on through a stall too; false leaves them to the game |
| `DanglingParts` | true | The dangling parts swing at their own pace; false leaves them swinging in jerks |

The mod writes what it does to MelonLoader's `Latest.log` under `[GuestLite]`: the first pass in one line, then each car
out and back with its distance (up to 40 such lines a visit, the rest only counted), whether the bridge is on and that
it works, the parts found on the first car that has them, and a summary of each part on leaving a session.

## Building

1. The .NET 6 SDK (or newer).
2. Over the Hill with MelonLoader 0.7.3, started once, so that MelonLoader generates `MelonLoader/Il2CppAssemblies` in the
   game's folder.
3. That folder copied to `ref/Il2CppAssemblies` at this repository's root. It is not committed: the assemblies are
   generated from the game.
4. `dotnet build src/GuestLite/GuestLite.csproj -c Release` gives `src/GuestLite/bin/Release/net6.0/GuestLite.dll`, which
   goes into the game's `Mods` folder.

## Changes

**0.4.0** – played 21 and 22 November 2026 by two players as guests (43 and 131 minutes, the same build) with no error.

- The other cars this game simulates are drawn on through a host's stall like the driven one, each by its own velocity
  (`BridgeOthers`): in the play test of 0.3.1, 15 of the 16 stalls came while the host's car was in the guest's
  simulation, and it stood and jumped while the guest's own car moved on.
- The other players' cars leave the simulation beyond 400 m and come back within 300 m (`PlayersOutBeyond`,
  `PlayersBackWithin`); the wrecks keep 150 and 120 m. At 120–150 m the host's car changed over eight times, in view.

**0.3.1** – not released on its own; played 21 November 2026 as a guest for 17 minutes with no error. The fixes of a code review of
20 November 2026.

- The bridge's return no longer divides by a factor that decays to zero: a return that the host's corrections kept alive
  for about 14 s would have written a number that is not finite into the game's offset. It also takes the game's
  rotation corrections in now, and knows the game's own reset of its offset.
- The bridge starts exactly at Fusion's limit and where the game's drawing of its last tick ends: above 50 fps it no
  longer starts in an ordinary frame without a tick, and the car is no longer drawn up to a tick of travel ahead.
- The bridge's self-check compares the movement on the screen with the movement the bridge commanded, and needs two
  failures to switch the bridge off. It used to fail on an offset the game had left, on frames held past
  `BridgeMaxSeconds`, and above 100 fps.
- Far cars: a car that cannot be read no longer stops the pass; three failing passes in a row put every car back and
  switch the part off for the visit; the game's own flag is the truth on every pass; errors are counted per visit and
  named in the summary.
- Each part sits behind its own guard: after a game update that takes away a name a part uses, that part is off with
  one line in the log, where every frame used to log an exception.
- The hook on the physics step goes in on the first visit as a guest, not when the game starts.
- A freshly spawned car's dangling parts are found within a second, not after ten.
- Every log line carries `[GuestLite]`: the lines written straight from the frame's own methods used to lose it.
- Limits for `OutBeyond`, `BackWithin` and `BridgeMaxSeconds`; the join line prints the values in use.
- Gone, because it could not run: the count of cars "put back by Fusion", the put-back when this game takes a session
  over, the memory of a car's kinematic state.

**0.3.0** – the first release: far cars out of the simulation, the bridge over a host's stall, the dangling parts.

## Feedback

Comments and issues are welcome, especially on anything that could break a session or a save.
