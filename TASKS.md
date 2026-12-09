# Driver Times 2: Task List

Task file for the AI coding agent (OpenCode). Source: GDD working draft v0.5.
Deadline: **January 15, 2027**. Solo developer. Engine: Unity. Online-only multiplayer.

---

## 1. Agent protocol (read this first)

1. **Pick the next task.** Work top to bottom. Choose the first task that is `[ ]` (open) and whose `Depends` tasks are all `[x]`.
2. **Read the task fully** (Goal, Done when, Notes) before touching code. If the GDD section is listed, reread it in `docs/GDD.md` (if present).
3. **Work only on that task.** Do not start other tasks or add features that are not listed. Items in section 7 (Out of scope) are forbidden.
4. **Verify "Done when."** Run the project, tests or editor checks that prove it. If a check needs real humans or several clients (tag `HUMAN`), implement everything you can, then mark the task `[~]` (needs human test) and write what the human must check.
5. **Mark progress in this file** by editing the checkbox:
   - `[ ]` open
   - `[~]` implemented, waiting for human verification
   - `[x]` done and verified. Append ` (done YYYY-MM-DD, commit abc1234)` to the task title line.
   - `[!]` blocked. Add a `Blocked:` line with the reason and what is needed.
6. **Commit** after each task: `T-XXX: short description`. Keep commits small. Commit this file together with the code.
7. **Decisions.** When you pick a value or approach that the GDD leaves open, add a row to section 8 (Decisions Log). Use the suggested default if one is given.
8. **Do not invent scope.** If something is ambiguous and not covered by a default, mark the task `[!]` and ask the developer.
9. **Never delete tasks.** If a task becomes unnecessary, mark it `[x]` and note `Skipped: reason`.
10. **Keep the build green.** Do not leave the project in a state that does not compile.

### Conventions

- **ID format:** `T-<Epic letter><number>`, for example `T-B03`.
- **Size:** S = about half a day, M = about 1 day, L = about 2 days (agent-effort guide, not a limit).
- **Priority:** MUST, SHOULD, COULD. Do all MUST tasks of a milestone before its SHOULD and COULD tasks.
- **Tags:** `HUMAN` = needs a person or multiple clients to verify. `SPIKE` = time-boxed experiment, record the result in the Decisions Log.
- **Network rule of thumb:** the server (host) is authoritative for vehicle physics, laps, resets, oil and results. Clients send inputs and render state.

### Milestone and schedule overview

| Milestone | Target dates | Result |
|---|---|---|
| M0 Spike | Nov 4 to Nov 17 | Two players control one car online |
| M1 Core driving | Nov 18 to Nov 24 | Smooth shared car, independent cameras, four clients |
| M2 Race loop | Nov 25 to Dec 8 | Start, three laps, finish, results |
| M3 Recovery and failure | Dec 9 to Dec 15 | Reset, 2 s invulnerability, DNF |
| M4 Chaos | Dec 16 to Dec 29 | Collisions, jumps, cracks, oil can |
| M5 Lobby and polish | Dec 30 to Jan 5 | Friend lobby, art, UI, sound |
| M6 Release candidate | Jan 6 to Jan 15 | Frozen, tested build and submission |

If a milestone slips, cut SHOULD/COULD tasks from **later** milestones. Never cut M2.

---

## 2. M0: Spike (online shared-vehicle proof)

- [x] **T-A01 Decide Unity version and networking solution** (M, MUST, SPIKE) (done 2026-12-02, commit pending)
  - Goal: Pick one Unity LTS version and one networking library.
  - Notes: Compare 2 to 3 options (for example Netcode for GameObjects, Mirror, Photon Fusion). Criteria: server-authoritative physics support, free tier, ease for solo dev, relay/NAT support.
  - Done when: Choice and reasons are in the Decisions Log and the project is created with that version.
  - Depends: none

- [x] **T-A02 Set up repository and project structure** (S, MUST) (done 2026-12-02, commit pending)
  - Goal: Unity project in git with a Unity-appropriate `.gitignore`, folders (`Scripts`, `Prefabs`, `Scenes`, `Art`, `Audio`, `UI`), and Git LFS rules for binary assets.
  - Done when: Project opens cleanly from a fresh clone and a README explains how to run it.
  - Depends: T-A01

- [x] **T-A03 Basic host/join connection** (M, MUST) (done 2026-12-02, commit pending)
  - Goal: One player hosts a session, others join (direct connection or relay as chosen).
  - Done when: Four editor/build instances connect to one session and each sees the player count.
  - Depends: T-A02
  - Tags: HUMAN (multi-instance test)
  - Verified 2026-12-02: editor host plus three standalone builds all showed `Players: 4`.
  - Implemented: direct-IP host/join through Unity Transport. Open `Assets/Scenes/A03_HostJoin.unity`, press Play, then use the Host/Join buttons. No Relay or Unity Cloud account is needed.
  - Repeatable test:
    1. Open `Assets/Scenes/A03_HostJoin.unity`, press Play, and click **Host** (UDP port 7777). Confirm the screen shows `Players: 1`.
    2. Build the project once, launch three copies, and click **Join** in each with address `127.0.0.1` and port `7777`. Alternatively launch each build with `-join 127.0.0.1 -port 7777`.
    3. Confirm all four windows show `Players: 4` and the same four client IDs.
    4. Click **Leave** in one client; confirm the count drops to 3 in the host and the two remaining clients.
    5. Optional LAN check: host on one PC and join from another with the host's IPv4 address; allow UDP 7777 through the firewall.

- [x] **T-A04 Sync a test object across clients** (S, MUST) (done 2026-12-02, commit pending)
  - Goal: A moving cube replicated to all clients.
  - Done when: Movement appears on all clients without obvious jitter.
  - Depends: T-A03
  - Implemented 2026-12-02: `A04_SyncTest` scene spawns one server-authoritative cube from `A04TestCube.prefab`; `MovingTestCube` moves it and `NetworkTransform` replicates the pose with interpolation. The default network prefab list is wired through `NetworkBootstrap`.
  - Repeatable test:
    1. Open `Assets/Scenes/A04_SyncTest.unity`, press Play, and click **Host**. Confirm the cube appears and orbits.
    2. Build the project and launch two or three copies. Click **Join** with `127.0.0.1` and port `7777` (or use `-join 127.0.0.1 -port 7777`).
    3. Confirm the cube exists in every window, moves in the same direction, and looks smooth. Join late to confirm the cube is spawned for the new client.
  - Verified 2026-12-02: host plus two or three build clients all showed the cube moving in sync without obvious jitter; late join also received the cube.

- [~] **T-B01 Build placeholder car prefab** (M, MUST)
  - Goal: Simple low-poly double-decker made of two stacked compact-car shapes with a Rigidbody and wheel colliders.
  - Notes: Primitive shapes are fine. Art comes later.
  - Done when: The car drives on a flat plane offline using one keyboard.
  - Depends: T-A02
  - GDD: sections 2, 4
  - Implemented 2026-12-03: `Assets/Prefabs/B01_PlaceholderCar.prefab` is a two-car stack of primitive boxes with a Rigidbody, four WheelColliders, anti-roll and a low center of mass. `PlaceholderCarController` reads one keyboard; `CarFollowCamera` follows the car. `Assets/Scenes/B01_PlaceholderCar.unity` adds the car to a flat plane and is registered in the build settings.
  - Repeatable test:
    1. Open `Assets/Scenes/B01_PlaceholderCar.unity` and press Play.
    2. Drive with W (accelerate), S (brake then reverse), A/D (steer) and Space (handbrake).
    3. Confirm the car accelerates, steers, brakes, reverses, and stays upright at normal speeds on the flat plane.
  - Awaiting human check: batch-mode structural and automated physics drive checks pass (57 m forward in 6 s, upright), but the keyboard controls still need one manual Play-mode run.

- [x] **T-B02 Split input into Steering and Pedals roles** (M, MUST) (done 2026-12-03, commit pending)
  - Goal: Steering input (steer left/right) and Pedals input (accelerate, brake, reverse) are separate components, each owned by a different player.
  - Done when: In offline test mode, two input sources control one car; neither role can affect the other's controls.
  - Depends: T-B01
  - GDD: sections 4, 6
  - Implemented 2026-12-03: `SteeringInput` owns only the `Horizontal` axis; `PedalsInput` owns only the `Vertical` axis and the Space handbrake. `PlaceholderCarController` references both role components and no longer reads `Input` itself. `Assets/Scenes/B02_SplitRoles.unity` adds a live per-role overlay and is registered in the build settings.
  - Repeatable test:
    1. Open `Assets/Scenes/B02_SplitRoles.unity` and press Play.
    2. Player 1 holds A/D or left/right; confirm only the steering line changes and the car turns.
    3. Player 2 holds W/S or up/down and Space; confirm only the throttle/handbrake lines change and the car drives or brakes without steering.
    4. Hold both roles' keys together; the car should steer and drive at the same time.
  - Automated check 2026-12-03: batch-mode prefab and scene wiring passed, and controller isolation passed (steering changes the steer angle with zero motor/brake torque; throttle changes rear motor torque with zero steer; handbrake brakes with zero steer).
  - Verified 2026-12-03: manual Play-mode run passed; the two keyboard roles drive the same car and each overlay line responds only to its own keys. Batch-mode structural and controller-isolation checks also passed.

- [~] **T-B03 Server-authoritative shared vehicle** (L, MUST, SPIKE)
  - Goal: Steering player and Pedals player send inputs to the server. The server simulates the car and replicates its state.
  - Done when: Two remote clients control one car online and the car moves correctly for both.
  - Depends: T-A04, T-B02
  - Notes: This is the highest-risk task. Time-box to 4 working days. Record outcome and any simplification in the Decisions Log.
  - Tags: HUMAN, SPIKE
  - Automated check 2026-12-03: batch-mode generation and validation passed. The B03 prefab has a valid NetworkObject hash, a server-authoritative interpolated NetworkTransform, a NetworkRigidbody, and wired wheel/input references. The scene contains no baked car; the host-only spawner creates the prefab, clients bind the follow camera on spawn, the prefab is registered in `DefaultNetworkPrefabs`, and B03 is in the build list. Server-input physics moved the car 59.2 m forward over 6 s and kept it upright.
  - Human check 2026-12-03: build the project and launch three instances. Click **Host** in one (do not take a role); click **Join** with `127.0.0.1:7777` in the other two. In one client click **Take Steering**, in the other click **Take Pedals** (or launch with `-role steering` / `-role pedals`). Confirm all three windows show the same car; steering turns it, pedals drive/brake/reverse/handbrake it, and holding both roles together steers while accelerating. Each panel must list the owning client for both roles, and the host (which took no role) must be refused if it tries to take an already-held role. Use this run to record latency/jitter for T-B04; the panel now shows client RTT/jitter and host-side per-client RTT.

- [~] **T-B04 Spike go/no-go review** (S, MUST)
  - Goal: Write a short result: latency feel, jitter, what must change.
  - Done when: Decisions Log has an entry with "continue as is" or "simplify to X".
  - Depends: T-B03
  - Tags: HUMAN
  - Provisional review 2026-12-03: **continue as is** for M0. Host-authoritative physics, role-owned 30 Hz unreliable input RPCs, and server-written `NetworkRigidbody`/`NetworkTransform` state remain the simplest design that passed the automated role-isolation and drive checks. Nothing must change before M1; B05 already covers hiding residual jitter with client-side interpolation. The only open risk is feel at real latency, so the decision stays provisional until the human run below.
  - Measurement 2026-12-03: `SharedCarHud` now shows client `RTT` and smoothed `jitter`, and on the host shows each remote client's RTT. Values come from Unity Transport via `NetworkTransport.GetCurrentRtt`, so they measure the real session rather than a local estimate.
  - Human check (required to mark done): open `Assets/Scenes/B03_SharedVehicle.unity`, build once, and launch three instances. Host in one and join with `127.0.0.1:7777` in the other two; take Steering in one client and Pedals in the other. Drive a mixed course for at least 60 s (accelerate, brake, reverse, tight turns, handbrake) and record each client's `RTT` and `jitter`. Confirm the car responds promptly to both roles and the remote car does not visibly step or jitter. If the same-machine run is clean, repeat with the host on a second PC over LAN and allow UDP 7777.
  - What must change if the human run fails: if jitter is visible, keep the authority model and implement the B05 interpolation/smoothing first; if input response near 100 ms is still unacceptable after B05, simplify to client-side prediction of the local role input with server reconciliation. Do not move vehicle physics to clients.

---

## 3. M1: Core driving

- [~] **T-B05 Client-side smoothing and interpolation** (M, MUST)
  - Goal: Remote clients interpolate vehicle state to hide jitter.
  - Done when: Car motion looks smooth with 100 ms simulated latency.
  - Depends: T-B04
  - Automated check 2026-12-03: batch-mode validation passed on Unity `6000.3.12f1`. The B03 prefab now keeps its physics root and WheelColliders in place and moves the body/wheel visuals under a `VisualRoot`. `RemoteVehicleSmoother` renders that root from a timestamped pose buffer about 50 ms behind the newest replicated pose, then applies a short exponential follow; it snaps on one-frame teleports so resets cannot sweep the car across the map. Remote steer and wheel-spin visuals are smoothed too, with unwrapped wheel spin so they always follow the direction of travel. The buffer simulation at 30 Hz state and 100 ms latency produced a maximum 0.25 m frame step against 0.25 m expected, 0.028 m step deviation, 0.50 m maximum lag from the ideal delayed pose, and held extrapolation to its 2.5 m cap through a network stall.
  - Human check (required to mark done): open `Assets/Scenes/B03_SharedVehicle.unity`, build once, and launch three instances. Host in one and join with `127.0.0.1:7777` in the other two; take Steering in one client and Pedals in the other. Launch the clients with `-latency 100`, or use the client panel's **Cycle simulated latency (0 / 100 / 200 ms)** button to select 100 ms. Drive a mixed course for at least 60 s (accelerate, brake, reverse, tight turns, handbrake) and watch the remote car from the host and the other client. Motion must stay smooth with no visible tick stepping or jitter, the wheels must steer and spin smoothly, and no part of the car may separate from the body. Repeat at 0 ms and 200 ms to confirm the difference. The simulated latency adds delayed pose playback to the visual car; it does not delay input RPCs. For real transport latency, use Unity Multiplayer Tools' Network Simulator or a LAN/network conditioner.

- [~] **T-B06 Role assignment inside a session** (S, MUST)
  - Goal: Server assigns each connected player a team (1 or 2) and a role (Steering or Pedals). Temporary: assign by join order.
  - Done when: Four connected players are mapped to two cars, each with one Steering and one Pedals player.
  - Depends: T-B03
  - GDD: sections 4, 6
  - Implemented 2026-12-09: Added SessionRoleAssignment (server-owned spawned NetworkObject + NetworkList<PlayerAssignmentEntry>) that assigns the first four clients by join order to fixed slots: Team 1 Steering, Team 1 Pedals, Team 2 Steering, Team 2 Pedals. SharedCarNetworkController now has a team id and only accepts steering/pedal input from the server-assigned owner for that team/role; manual role-claim buttons were replaced with an assignment status/readback (manual swaps are refused). SharedCarSpawner spawns the session-state prefab before spawning the Team 1 car, and the B03 scene/default network prefab list were wired for the new session-state prefab. SharedCarHud shows the full 4-slot assignment table and routes local input to the local player's assigned car when present.
  - Automated check 2026-12-09: static code inspection only in this environment (Unity batch build/tests not run). Verified join-order slot template covers two teams x two roles, disconnect clears only the disconnected client's slot, and non-assigned/manual-swap input requests are rejected by the server.
  - Awaiting human check: open Assets/Scenes/B03_SharedVehicle.unity, build once, host in one instance, and join three more clients (total 4). Confirm each client gets a unique slot in order (Team 1 Steering/Pedals, Team 2 Steering/Pedals) on all screens, each assigned player can control only their assigned half, a 5th join is refused/no-slot, and disconnecting one client frees that slot. Note: B07 will spawn the second Team 2 car; until then Team 2 assignment is visible but only the Team 1 car exists.

- [~] **T-B07 Second car and team spawning** (S, MUST)
  - Goal: Two teams, two cars, spawn points.
  - Done when: Both cars exist online and each is controlled by its own team.
  - Depends: T-B06
  - Implemented 2026-12-09: `SharedCarSpawner` now spawns one server-authoritative car per configured team spawn point (Team 1 and Team 2), configuring each car's team before `NetworkObject.Spawn`. The B03 scene has both spawn points (Team 1 at `(0, 0.4, 0)`, Team 2 at `(-8, 0.4, 0)`, both facing +Z). The existing server assignment already routes each team's steering/pedals owner to the car with that team id, so each car accepts input only from its own two assigned players. The follow camera now binds to the local player's assigned car and only falls back to Team 1 while the assignment is still replicating. The HUD lists both spawned team cars and their steering/pedals owners.
  - Automated check 2026-12-09: Unity `6000.3.12f1` batch-mode B07 validation passed. The car prefab loads with a `NetworkObject` and two independently configurable instances; the assignment template covers both teams and both roles; the scene spawner has valid Team 1 and Team 2 spawn points 8 m apart near the ground; and the car prefab is registered in `DefaultNetworkPrefabs`.
  - Awaiting human check: open `Assets/Scenes/B03_SharedVehicle.unity`, build once, host in one instance, and join three more clients (total 4). Confirm two distinct cars appear at the two spawn points on every screen. Each car must accept input only from the two players shown against its team in the assignment table; Team 1's assigned players drive the car at `(0, 0.4, 0)` and Team 2's assigned players drive the car at `(-8, 0.4, 0)`. Confirm a player cannot move the other team's car, both cars move smoothly, and the local camera follows the player's own team car.

- [ ] **T-B08 Independent third-person camera per player** (M, MUST)
  - Goal: Each player has their own follow camera, mouse-controlled viewpoint (orbit around the car).
  - Done when: Both teammates can look in different directions at the same time on their own screens.
  - Depends: T-B07
  - GDD: sections 2, 12

- [ ] **T-B09 Driving feel tuning pass** (M, SHOULD)
  - Goal: Tune mass, suspension, grip, steering sensitivity so the car is goofy but controllable.
  - Done when: A short test lap feels fun with two people.
  - Depends: T-B08
  - Tags: HUMAN

- [ ] **T-B10 Four-client test and bug list** (S, MUST, HUMAN)
  - Done when: Four players drive two cars at once and a bug list is added to the Issues section (section 9).
  - Depends: T-B08

---

## 4. M2: Race loop

- [ ] **T-C01 Greybox race track** (L, MUST)
  - Goal: A closed circuit with walls or boundaries, enough length for three laps in about 2 to 4 minutes, no shortcuts.
  - Done when: Cars can drive a full lap without leaving the track.
  - Depends: T-B07
  - GDD: section 5
  - Notes: Make the track visually simple (greybox). No checkpoints visible to players.

- [ ] **T-C02 Start/finish lap gate** (M, MUST)
  - Goal: Server-side trigger that counts a lap only when crossed in the correct direction, with simple anti-cheat validation (must have passed enough of the track).
  - Done when: Driving backward or reversing through the gate does not give a lap.
  - Depends: T-C01
  - GDD: section 5 (lap detection)
  - Notes: Use an internal ordered set of invisible progress triggers if needed for validation. These are not player-facing checkpoints.

- [ ] **T-C03 Three-lap counter and finish detection** (M, MUST)
  - Goal: Track each team's lap count. First team to complete three laps wins.
  - Done when: Race ends with correct winner; the second team's finish is also recorded.
  - Depends: T-C02

- [ ] **T-C04 Start grid and countdown** (M, MUST)
  - Goal: Cars start on grid positions, controls locked during a 3-2-1-GO countdown, then unlocked.
  - Done when: Both teams start together; nobody can move before GO.
  - Depends: T-C01, T-B07
  - Notes: GDD marks this TBD. Defaults: 2 grid slots, 3 s countdown. Log it.

- [ ] **T-C05 Race state machine** (M, MUST)
  - Goal: Server states: WaitingForPlayers, Countdown, Racing, Finished, Results.
  - Done when: State changes replicate to all clients and the match can restart from the beginning.
  - Depends: T-C03, T-C04

- [ ] **T-C06 Race HUD** (M, MUST)
  - Goal: Show lap (x/3), position (1st/2nd), role hint, and the countdown.
  - Done when: HUD is correct on all four clients.
  - Depends: T-C05

- [ ] **T-C07 Results screen** (M, MUST)
  - Goal: Final leaderboard with team, finishing order and a DNF slot (DNF logic comes in M3).
  - Done when: Screen appears for all players after the race and offers "Back to lobby" or "Quit".
  - Depends: T-C05
  - GDD: section 5

- [ ] **T-C08 Out-of-bounds recovery (simple)** (S, SHOULD)
  - Goal: If a car leaves the track area, the server places it back on the track (reuses the reset logic later).
  - Done when: Falling off the map does not break the race.
  - Depends: T-C05
  - Notes: GDD marks track boundary recovery TBD. Default: walls plus an out-of-bounds trigger that triggers a reset.

- [ ] **T-C09 Full-race playtest** (M, MUST, HUMAN)
  - Done when: Four humans finish a three-lap race from start to results, twice in a row, without restarting the app.
  - Depends: T-C06, T-C07

---

## 5. M3: Recovery and failure

- [ ] **T-D01 Detect flipped or stuck vehicle** (M, MUST)
  - Goal: Server detects when the car is upside down, on its side or not moving for a set time.
  - Done when: Flipping the car shows "Hold R to reset" on both teammates' HUDs; a car that rights itself clears the prompt.
  - Depends: T-C05
  - GDD: section 8
  - Notes: If the car rights itself and is driveable, play continues with no reset.

- [ ] **T-D02 Both-teammates hold-R reset request** (M, MUST)
  - Goal: Each player holds R. The reset triggers only when both hold at the same time for the hold duration.
  - Done when: One player holding R does nothing; both holding R triggers a reset.
  - Depends: T-D01
  - Notes: Default hold time 2 s. Show a progress bar per teammate. Log the choice.

- [ ] **T-D03 Reset placement** (M, MUST)
  - Goal: Server moves the car a few meters back along the track to a safe spot, upright, velocity cleared.
  - Done when: After reset the car faces the correct direction and is not inside walls or another car.
  - Depends: T-D02
  - Notes: Use the last known good position on the track path, about 5 m behind. Log the safe-placement rule.

- [ ] **T-D04 Two-second invulnerability** (S, MUST)
  - Goal: After reset the car is invulnerable for 2 seconds, with a visible effect (flashing or tint).
  - Done when: Invulnerability starts on reset and ends after 2 s on all clients.
  - Depends: T-D03
  - GDD: sections 4, 8
  - Notes: GDD does not define what it protects against. Default: collision damage and oil effects. Log it.

- [ ] **T-D05 Reset cooldown and abuse guard** (S, SHOULD)
  - Goal: Prevent spamming reset to gain position.
  - Done when: A second reset within the cooldown is refused with a message.
  - Depends: T-D04
  - Notes: Default cooldown 10 s. Resets must never move the car forward on the track.

- [ ] **T-G01 Detect player and team disconnects** (M, MUST)
  - Goal: Server knows when a player leaves and treats the team as disconnected if either teammate is gone.
  - Done when: Killing one client's process produces a disconnect event on the server.
  - Depends: T-C05
  - GDD: sections 4, 5

- [ ] **T-G02 In-race disconnect behavior** (M, MUST)
  - Goal: Disconnected team's car is frozen (or removed) per the policy below and does not block the track.
  - Done when: Race continues for the remaining team without errors.
  - Depends: T-G01
  - Notes: GDD marks this TBD. Suggested default: remove the car's collision and hide it after 5 s. Log it.

- [ ] **T-G03 DNF ranking** (S, MUST)
  - Goal: Disconnected team is ranked last and shown as DNF on the final results.
  - Done when: Results screen shows the disconnected team last with "DNF".
  - Depends: T-G02, T-C07
  - GDD: sections 4, 5

- [ ] **T-G04 Handle the last team standing** (S, SHOULD)
  - Goal: If one team disconnects, the other team can still finish and win.
  - Done when: Remaining team completes three laps and sees a correct result.
  - Depends: T-G03

- [ ] **T-D06 Reset and disconnect playtest** (S, MUST, HUMAN)
  - Done when: Humans test flipping, resetting, and a client quitting mid-race. Bugs are logged.
  - Depends: T-D04, T-G03

---

## 6. M4 to M6: Chaos, lobby, polish, release

### M4: Chaos

- [ ] **T-E01 Online car-to-car collision tuning** (L, MUST)
  - Goal: Cars bump into each other with believable, fun reactions that stay consistent across clients.
  - Done when: Repeated head-on and side collisions do not cause teleporting, explosions or desync.
  - Depends: T-B09, T-D04
  - GDD: sections 4, 9
  - Notes: Clamp maximum impulse and angular velocity if needed to keep control.

- [ ] **T-E02 Small jumps** (S, MUST)
  - Goal: Ramps on the track that launch the car slightly.
  - Done when: Cars land stably and sync correctly.
  - Depends: T-C01, T-E01

- [ ] **T-E03 Track cracks** (M, MUST)
  - Goal: Cracks that disturb the car (for example, a bump or slowdown) when driven over.
  - Done when: Cracks have a clear, readable look and a consistent effect on all clients.
  - Depends: T-C01
  - GDD: sections 4, 9

- [ ] **T-E04 Collision damage affecting handling** (M, COULD)
  - Goal: Heavy hits reduce handling (for example, pulling to one side) for a short time.
  - Done when: Effect is visible, temporary and replicated.
  - Depends: T-E01

- [ ] **T-F01 Jerry can pickup** (M, SHOULD)
  - Goal: Collectible can on the track. Driving into it gives the team one oil charge.
  - Done when: Pickup disappears for everyone and the team's HUD shows the charge.
  - Depends: T-C05
  - Notes: Default respawn 15 s. Log it.

- [ ] **T-F02 Shared one-can team inventory** (S, SHOULD)
  - Goal: One shared slot per team, capacity one. Picking up another can while holding one does nothing.
  - Done when: Both teammates see the same state at all times.
  - Depends: T-F01
  - GDD: section 7

- [ ] **T-F03 Oil deployment input** (S, SHOULD)
  - Goal: Either teammate presses one button to deploy.
  - Done when: Either player can trigger deployment and the charge is consumed once.
  - Depends: T-F02
  - Notes: Default key: Space (or gamepad button). Log it.

- [ ] **T-F04 Oil puddle spawn behind the car** (M, SHOULD)
  - Goal: Server spawns a puddle trigger behind the deploying car.
  - Done when: Puddle appears at the same place for all clients.
  - Depends: T-F03
  - Notes: Default size about 4 m wide, lifetime 8 s. Log it.

- [ ] **T-F05 Oil effect on cars** (M, SHOULD)
  - Goal: A car driving over oil loses grip (reduced steering and braking control).
  - Done when: Effect is noticeable, temporary and not game-breaking.
  - Depends: T-F04
  - Notes: Decide whether the deploying team can be affected. Default: yes, after 1 s. Log it.

- [ ] **T-F06 Oil edge cases** (S, COULD)
  - Goal: Handle the deploying team resetting or disconnecting, and invulnerability.
  - Done when: Oil persists until its lifetime ends and an invulnerable car ignores the oil effect.
  - Depends: T-F05, T-D04, T-G02

- [ ] **T-E05 Chaos playtest** (M, MUST, HUMAN)
  - Done when: Playtest 1 completed with four players. Notes on fun and control are added to section 9.
  - Depends: T-E01, T-E03

### M5: Lobby and polish

- [ ] **T-H01 Main menu and lobby UI** (M, SHOULD)
  - Goal: Menu with Create Lobby, Join Lobby, Quit.
  - Done when: Players can create and join a lobby and see who is inside.
  - Depends: T-C05

- [ ] **T-H02 Friend lobby role selection** (M, SHOULD)
  - Goal: Lobby assigns teams, lets players choose Steering, Pedals or Random, and starts the race.
  - Done when: Four players pick roles and the race starts with the right setup.
  - Depends: T-H01, T-B06
  - GDD: section 6

- [ ] **T-H03 Quick Play with role preference** (L, COULD)
  - Goal: Queue with Steering, Pedals or Random, and compatible-teammate matching.
  - Done when: Four queued players form two teams that respect preferences when possible.
  - Depends: T-H02
  - Notes: Only if time allows. Fallback rule TBD. Default: after 20 s, assign remaining players Random.

- [ ] **T-I01 Low-poly art pass for car and track** (L, SHOULD)
  - Done when: Car, track, props and pickups use consistent low-poly style.
  - Depends: T-E05

- [ ] **T-I02 Sound effects and music** (M, COULD)
  - Done when: Engine, collision, reset, countdown and oil sounds exist.
  - Depends: T-E05

- [ ] **T-I03 UI polish and controls screen** (M, SHOULD)
  - Done when: Roles, inputs and reset instructions are shown before the race.
  - Depends: T-H02

### M6: Release candidate

- [ ] **T-I04 Feature freeze (around Jan 6)** (S, MUST)
  - Done when: Only bug fixes are made after this task is checked.
  - Depends: T-E05

- [ ] **T-I05 Bug-fix pass from playtests** (L, MUST)
  - Done when: No known crash or desync that stops a race from finishing.
  - Depends: T-I04

- [ ] **T-I06 Playtest 2 and acceptance check** (M, MUST, HUMAN)
  - Goal: Verify every item in section 10.
  - Depends: T-I05

- [ ] **T-I07 Build and package** (M, MUST)
  - Done when: A Windows build runs from a clean machine and instructions are in the README.
  - Depends: T-I05

- [ ] **T-I08 Submission materials** (M, MUST)
  - Done when: All artifacts required by the instructor are ready.
  - Depends: T-I07
  - Notes: Required artifacts are still unknown. Ask the developer.

---

## 7. Out of scope (do not implement)

Detachable car parts, vehicle splitting and team respawn after catastrophic damage, XP and rewards, garage and upgrades, cosmetics, rank-based matchmaking, boost, tutorial, local (offline) multiplayer, lobbies larger than 2 teams (the 10-team maximum is a later goal), shortcuts and visible checkpoints.

## 8. Decisions log

| Date | Question | Decision | Reason | Revisit if |
|---|---|---|---|---|
| 2026-12-02 | Which Unity version? | Unity 6.3 LTS, pinned to 6000.3.12f1. | LTS is supported through December 2027, past the January 2027 deadline; the installed editor passed a clean batch-mode project open. Avoids a mid-project engine upgrade. | A later 6.3 LTS patch is required for a package fix or the project outlives 6.3 LTS. |
| 2026-12-02 | Which networking solution? | Netcode for GameObjects (NGO) 2.14.0 with Unity Transport, player-host authoritative, plus Unity Relay through Multiplayer Services 2.5.0. | First-party Unity stack; free/MIT core; host-authoritative NetworkBehaviour/RPC model fits the shared car; Relay provides NAT traversal with a free tier of 50 average monthly CCU, enough for four-player tests. Mirror's core is free but needs extra relay/NAT infrastructure; Photon Fusion is proprietary, has a smaller free tier and a steeper authority learning curve. | Relay free-tier limits are exceeded, or host migration or dedicated servers become required. |
| 2026-12-02 | A03 connection path: Relay or direct IP? | Direct IP through Unity Transport for the A03 host/join spike. Relay remains the intended shipping path. | The project is not yet linked to Unity Cloud Services, so Relay cannot be configured or tested. Direct IP allows the required four-instance test now and uses the same transport that Relay will use later. | As soon as the Unity Cloud project is linked, or before M5 lobby work; then add Relay join codes and repeat the four-client test. |
| 2026-12-02 | How should A04 replicate the moving test object? | A server-authoritative `NetworkTransform` on a dynamically spawned `A04TestCube` prefab, with interpolation enabled and the prefab registered in the default network prefab list. | Uses the same spawn path and transform synchronization the car will use, without custom serialization. Interpolation removes tick stepping, and a real prefab avoids NGO's runtime-generated prefab-hash limitation. | Vehicle physics needs custom state sync, or `NetworkTransform` jitter is still obvious at higher latency. |
| 2026-12-03 | B01 placeholder car shape and offline controls? | Two stacked primitive compact-car forms (lower red body/cabin, upper blue body/cabin) on four WheelColliders; W/S accelerate and brake/reverse, A/D steer, Space handbrake. | Uses only primitives as allowed by the task and proves the full car assembly can be driven before B02 splits input into separate roles. Standard keyboard mapping keeps the manual test obvious. | The car proportions or control mapping change during B02/B09 tuning. |
| 2026-12-03 | B02 offline split-role key mapping? | Steering reads the `Horizontal` axis (A/D, left/right arrows, gamepad X); Pedals reads the `Vertical` axis (W/S, up/down arrows, gamepad Y) plus Space for handbrake. | Reuses the existing Input Manager axes so the split needs no new input setup, and the axes are disjoint so one role cannot change the other role's value. | Roles move to per-player gamepads or the new Input System in B06/B09. |
| 2026-12-03 | B03 how should two players control one server-authoritative car? | Continue with host-authoritative physics: the host simulates the existing `PlaceholderCarController`, each client claims one role and sends only that role's input through server RPCs at 30 Hz, and the server validates ownership, drives the car, and replicates pose with `NetworkRigidbody` plus a server-authoritative interpolated `NetworkTransform`; steer and wheel visuals replicate as server-written `NetworkVariable`s. Role pickup is a runtime HUD plus an optional `-role steering\|pedals` build argument for scripted clients. No simplification was needed for the spike. | Keeps all physics on the host, reuses the B01/B02 car unchanged offline, and avoids custom transform serialization; one role per client prevents either player from driving the other half, and role validation ignores stray input. | A dedicated server is required, input latency is unacceptable at 100 ms in T-B04, or per-player cameras/Relay change the connection model. |
| 2026-12-03 | B04 spike go/no-go: continue the B03 shared-vehicle design or simplify? | Continue as is (provisional). Keep host-authoritative physics, 30 Hz unreliable role input RPCs, and server-written `NetworkRigidbody` plus interpolated `NetworkTransform`. Nothing must change before M1; B05 adds client-side smoothing. The decision becomes final after the HUMAN B04 latency/jitter run. | B03 passed the automated role-isolation and server-drive checks, and all vehicle physics remains on one authoritative host. The only remaining risk is subjective input latency and visible jitter, which the B03 HUD now reports in real time as RTT and smoothed jitter. | If the B04 run shows visible jitter, do B05 smoothing first; if input lag is still unacceptable near 100 ms after B05, simplify to client-side prediction of the local role input with server reconciliation, or reduce replicated state. |
| 2026-12-03 | B05 how should remote clients hide replicated vehicle jitter? | Keep the server-authoritative root and `NetworkTransform` unchanged, move all visible car geometry under a `VisualRoot`, and render that root from a timestamped pose buffer about 50 ms behind the newest replicated pose plus a short exponential follow; smooth remote steer and wheel-spin visuals separately with unwrapped wheel angles. Add `-latency <ms>` and a HUD cycle button that extend the visual playback delay to 100 or 200 ms for the done-when check. | Physics and gameplay keep using the authoritative root, so smoothing cannot desync the shared car. The buffer absorbs tick stepping and short stalls, the follow removes residual velocity changes, and the separate wheel smoothing stops the 30 Hz replicated wheel state from stepping. Unity Transport's old debug simulator is a no-op in NGO 2.14 without Multiplayer Tools, so the playback delay is the available in-project way to exercise the 100 ms case. | `NetworkTransform` interpolation becomes visibly sufficient on its own, a Network Simulator/Multiplayer Tools dependency is adopted for testing, or the extra visual delay harms close-quarters driving. |

## 9. Issues and playtest notes

| ID | Found in | Description | Status |
|---|---|---|---|
| | | | |

## 10. Prototype acceptance criteria (from GDD section 12)

- [ ] Four remote players complete a race as two teams controlling two shared-input cars.
- [ ] Steering and pedal responsibilities are separate and reliable.
- [ ] A three-lap obstacle race can start and finish.
- [ ] Reset requires both players and applies 2-second invulnerability.
- [ ] Disconnected team appears last with DNF in final results.
- [ ] Independent player cameras function.
- [ ] Basic collisions work adequately online.
- [ ] Oil pickup and shared activation work (if reached).
- [ ] Playtests find the cooperation fun and the chaos sufficiently controllable.

## 11. Risks and fallbacks

| Risk | Warning sign | Fallback |
|---|---|---|
| Shared-vehicle sync | Jitter or input lag in M0 | Server-authoritative car, client smoothing, simpler physics |
| Collision sync | Cars teleport on contact | Soften collisions or use simplified bump logic |
| Reset and DNF consistency | Stuck or desynced cars | Server-side teleport to a fixed safe point |
| Oil replication | Puddle appears in different places | Spawn on server as a simple trigger zone |
| Scope and art creep | Days spent on models | Primitives until M5 |


| 2026-12-09 | B06 how should team/role assignment work before the lobby exists? | Server assigns by join order to four fixed slots: Team 1 Steering, Team 1 Pedals, Team 2 Steering, Team 2 Pedals. The assignment is replicated from a server-owned spawned session-state NetworkObject (NetworkList<PlayerAssignmentEntry>). Manual role picking is disabled for B06 (requests are accepted only when they match the assigned slot). Disconnect clears that client's slot; reconnect fills the next open slot. | Matches the task's temporary "assign by join order" rule, keeps authority on the server, and makes the mapping visible/testable without adding lobby UI. Clearing on disconnect avoids stale ownership and keeps B07/B08 spawning logic simple; full mid-race disconnect policy remains G01-G03. | H02 lobby role selection replaces join-order assignment, or G01-G03 requires reserved/reclaimable slots during a race. |
| 2026-12-09 | B07 where should the two team cars spawn? | Spawn both cars from the same networked prefab, configured per team before spawn, at two scene-configured points: Team 1 at `(0, 0.4, 0)` and Team 2 at `(-8, 0.4, 0)`, both facing +Z. The spawner keeps a team/position/rotation list so the points can be moved without code changes. | The spawn pair needs to be far enough apart that the cars cannot touch at start (8 m is over four car widths) and both face down the same test plane. Keeping the points in the spawner makes the B07 test independent of the future C01 track and C04 grid. | C04 start grid replaces these points, or the greybox track needs team-specific grid slots. |
