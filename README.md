# Driver Times 2

Driver Times 2 is a cooperative online arcade racer for PC. Two players share one
goofy double-decker car: one player steers, the other controls the pedals.

This repository is the Unity project for the game. It is currently at the start of
Milestone 0 (online shared-vehicle spike). The scenes are spike tests for host/join,
network object synchronization, and the offline placeholder car; there is no race
loop yet.

## Technology

- Unity 6.3 LTS, pinned to `6000.3.12f1`
- Netcode for GameObjects `2.14.0`
- Unity Transport `2.7.4`
- Unity Multiplayer Services `2.5.0` (Relay, planned; not wired yet)
- Git LFS for binary assets

## Requirements

- [Unity Hub](https://unity.com/download)
- Unity Editor `6000.3.12f1`
- Git
- Git LFS

## Getting started

1. Install Git LFS and initialize it once on your machine:

   ```powershell
   git lfs install
   ```

2. Clone the repository:

   ```powershell
   git clone https://github.com/adrianfoghis/GEF_Project.git
   cd GEF_Project
   ```

3. In Unity Hub, choose **Add project from disk** and select the repository root
   (the folder containing `Assets`, `Packages`, and `ProjectSettings`).

4. Open the project with Unity `6000.3.12f1`. The first open restores packages and
   imports assets, which can take a few minutes.

## Running the project

1. Open the project in the Unity Editor.
2. Wait for package restore and asset import to finish.
3. Confirm the Console has no package or compilation errors.
4. Open `Assets/Scenes/A04_SyncTest.unity` and press **Play**.

### Placeholder car (B01)

The B01 scene tests the offline placeholder car: two stacked primitive compact-car
shapes with a Rigidbody, four wheel colliders, anti-roll bars and a follow camera.
It is not networked yet. The car now takes its controls from two separate role
components; see the B02 section below.

1. Open `Assets/Scenes/B01_PlaceholderCar.unity` and press **Play**.
2. Drive on the flat plane with one keyboard:
   - **W** accelerate
   - **S** brake, then reverse
   - **A / D** steer
   - **Space** handbrake

The car uses the old Input Manager (`Horizontal` and `Vertical` axes), so the arrow
keys work as well as WASD.

### Split input roles (B02)

The car prefab has two independent input components. `SteeringInput` reads only the
horizontal axis (A/D or left/right arrows); `PedalsInput` reads only the vertical
axis (W/S or up/down arrows) plus the Space handbrake. The controller references
both and no longer reads `Input` itself.

1. Open `Assets/Scenes/B02_SplitRoles.unity` and press **Play**.
2. The on-screen overlay lists **Player 1 - Steering** and **Player 2 - Pedals** with
   the live value each role is providing.
3. Player 1 holds **A/D** or the left/right arrows. Only the steering value and the
   front wheel angle change; the throttle value stays at zero.
4. Player 2 holds **W/S** or the up/down arrows and **Space**. Only the pedal and
   handbrake values change; the steering value and front wheel angle stay at zero.
5. With both players acting together the car accelerates, brakes, reverses and turns.

### Server-authoritative shared car (B03)

B03 is the online shared-vehicle proof. The host simulates the existing placeholder
car; the steering player and the pedals player send only their own inputs to the
server, and every client renders the server's replicated pose and wheel state. The
host ignores input from any client that does not own the matching role.

1. Open `Assets/Scenes/B03_SharedVehicle.unity`.
2. Build the project once. `B03_SharedVehicle` is in the build list; before building,
   drag it to the top of the Build Settings scene list (the same workflow as the A03
   test) so the builds open it.
3. Launch three builds. In one window click **Host** and do not take a role, so both
   controllers are remote clients. In the other two windows click **Join** with
   `127.0.0.1` and UDP port `7777`.
4. In one client click **Take Steering**; in the other click **Take Pedals**.
5. Confirm all three windows show the same car. The steering client's A/D (or
   left/right arrows) turns the car. The pedals client's W/S (or up/down arrows)
   drives, brakes and reverses, and Space applies the handbrake. Hold both roles at
   once to confirm the car steers while accelerating.
6. Check each panel: **Steering** and **Pedals** name the owning client, and
   **Status** confirms the role you took. The host (which took no role) is refused
   if it tries to take an already-held role.
7. The panel reports the transport **RTT** and a smoothed **jitter** value on
   clients; the host lists each remote client's RTT. Record these numbers for the
   B04 spike review.

Builds can claim a role at startup after joining:

```powershell
DriverTimes2.exe -host
DriverTimes2.exe -join 127.0.0.1 -role steering
DriverTimes2.exe -join 127.0.0.1 -role pedals
```

### Client smoothing (B05)

B05 keeps the authoritative car root and `NetworkTransform` as the source of truth,
but all visible body and wheel geometry lives under a `VisualRoot`. Remote clients
render that root from a timestamped pose buffer about 50 ms behind the newest
replicated pose, then apply a short exponential follow. Steer and wheel-spin visuals
are smoothed separately, and one-frame teleports snap instead of sweeping the car
across the map. The follow camera targets the smoothed visual root, so camera motion
benefits from the same smoothing.

Test the 100 ms case in the B03 scene:

1. Open `Assets/Scenes/B03_SharedVehicle.unity`, build once, and launch three
   instances: one host and two clients on `127.0.0.1:7777`.
2. Join the clients with 100 ms of simulated visual latency:

   ```powershell
   DriverTimes2.exe -join 127.0.0.1 -latency 100 -role steering
   DriverTimes2.exe -join 127.0.0.1 -latency 100 -role pedals
   ```

   On a running client, the panel's **Cycle simulated latency (0 / 100 / 200 ms)**
   button does the same thing and shows the current total visual delay.
3. Drive a mixed course for at least 60 seconds. The remote car must move smoothly
   with no visible tick stepping or jitter, and its wheels must steer and spin
   smoothly. Compare 0, 100 and 200 ms to confirm the difference.

`-latency` extends the client-side playback delay to emulate receiving delayed pose
state; it does not delay input RPCs. For real transport latency, use Unity Multiplayer
Tools' Network Simulator or a LAN/network conditioner.

### Moving-cube sync test (A04)

The A04 scene proves that a dynamically spawned network object is replicated from
the host to every client. The host spawns one cube and moves it on an orbit; clients
receive the pose through `NetworkTransform` with interpolation enabled.

1. Open `Assets/Scenes/A04_SyncTest.unity` and press **Play**.
2. Click **Host**. A cube appears in front of the camera and starts orbiting.
3. Build the project once. `A04_SyncTest` is the first scene in the build list, so
   every build opens the same scene.
4. Launch two or three builds and click **Join** with `127.0.0.1` and UDP port `7777`.
5. Confirm the cube is visible in every window, moves in the same direction, and
   stays smooth rather than stepping between network ticks. Late joiners receive
   the cube as soon as they connect.

The cube is only spawned and moved by the host. Clients do not simulate it.

### Host/join connection test

The A03 scene connects players directly by IP through Unity Transport. It does not
need a Unity Cloud project or Relay.

1. Open `Assets/Scenes/A03_HostJoin.unity` and press **Play**.
2. Click **Host**. The screen should show `Players: 1`.
3. Build the project once (`File > Build Profiles` or `File > Build Settings`), then
   launch three copies of the build.
4. In each build, click **Join** with address `127.0.0.1` and UDP port `7777`.
5. All four instances should show `Players: 4` and the same four client IDs.
6. Click **Leave** in one instance and confirm the other three update to `Players: 3`.

The build's first scene is `A04_SyncTest`, so build clients open the A04 scene even
when an A03 editor hosts the session; the player count is still shared. For a
build-hosted A03 test, temporarily drag `A03_HostJoin` to the top of the Build
Settings scene list.

Builds also accept startup arguments to skip the buttons:

```powershell
DriverTimes2.exe -host -port 7777
DriverTimes2.exe -join 127.0.0.1 -port 7777
```

For a LAN test, host on one PC and join from another using the host's IPv4 address,
for example `-join 192.168.1.20`. Allow UDP port 7777 through the host's firewall.

## Repository layout

```text
Assets/
  Art/        Models, textures, materials, and visual assets
  Audio/      Music and sound effects
  Prefabs/    Reusable GameObjects and networked prefabs
  Scenes/     Unity scenes
  Scripts/    Gameplay and networking code
  UI/         UI assets, styles, and layouts
Packages/     Unity package manifest and lock file
ProjectSettings/  Unity project configuration
```

## Development notes

- Keep Unity's `.meta` files in version control.
- Add binary assets through Git LFS; the rules are in `.gitattributes`.
- Do not commit `Library`, `Temp`, `Logs`, or `UserSettings`.
