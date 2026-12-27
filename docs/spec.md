# Brute Route: spec

Target: Puck B1692, client only. No server mod is necessary.

## Goal

When a player joins a server and some routes are slow, the game joins on a fast
route. The player does nothing. When the mod cannot help, the join works the same
as without the mod.

## Terms

- **Route**: the network path of one connection. The addresses, the ports and the
  protocol select it.
- **Fast / slow port**: a local UDP port whose route is fast / slow.
- **TCP check**: short TCP connections that find the best possible ping.
- **Port test**: a UDP handshake from one local port, to measure its route.
- **Band**: a group of connections with about the same ping. An affected player has a
  fast band and a slow band.
- **Saved ping**: the ping of the slow band minus the ping of the selected port. It
  counts only when the first tested port was slow. The first port is random, like a
  normal join, so a fast first port saved nothing.

## Decisions (R, December 27, 2026)

- The tests run after the click on a server. The game has no "select" step: a click
  on a row joins immediately.
- The mod is made for all community servers. It does not
  matter how the player joins: server browser, Steam link, direct connect or another
  mod.
- The mod does nothing on a matchmaking server. The test is
  `ConnectionUtils.IsLineupServer(endPoint)`: the game uses it to know if a server is
  the match server of the player.
- It is an optional Workshop mod. No server requires it.
- It shows the bands and the saved ping in a game toast.
- The tests can be more aggressive and can take longer than the first limits (12 ports,
  5 seconds, 30 seconds between two tests).
- A Vultr ticket is out of scope for this repo.

## Behavior

### 1. TCP check

1. Open 12 TCP connections to the server address and game port, 3 at a time. Take
   the lower of the connection time and the time of one preview reply. Close it.
2. Find the bands: split the times at the lowest clear gap. The gap must be 10 ms or
   more, each band needs 2 or more connections, and the medians must be 10 ms or
   more apart (some lines have two routes that are only 13 ms apart). `best` = the lowest time.
3. If there is no clear split, but 2 or more connections are 12 ms or more above
   `best`, wait 500 ms and do the check again, 2 times at most. The slow route is a full
   link, and its delay goes down for short moments.
4. If fewer than 6 connections succeed, or there is one band, join normally. Do no
   UDP tests.

"Highest time minus lowest time" is not a good rule. In a simulation with the late
replies of the AT&T line, it found a false band in 58% of the checks. The rule above
found one in 0.6%.

### 2. Port tests, one at a time

For each port, up to 20 ports:

1. Open a UDP socket on a port that the OS selects (bind to port 0). Record the
   port number.
2. Send `ConnectionRequest` and time the `ConnectionAccept`. Take up to 3 samples
   with the same token.
3. The port is **good** when one sample is `best` + 10 ms or less, and
   not above the middle between the two bands. The recorded fast
   ports were never above this limit. With 15 ms, one real join accepted a slow port.
4. **Confirm** a good port: wait 600 ms and take up to 3 samples again. The later time
   counts. Slow ports looked good in 29 of 1425 recorded samples, and only 1 of these
   still looked good 0.6 seconds later. Stop the tests at the first confirmed port.
5. Always send `Disconnect` with the same token, then close the socket. Do this
   also after a timeout, an error or a cancel.

If no port is good, use the port with the lowest sample. If two ports do not answer,
UDP is blocked: join normally.

**Second join to the same server.** The mod keeps the good port of each server for 60 seconds
after the complete test. A join in this time tests this port first, and uses it if it is
still good. If it is not, the mod does a complete new test and keeps the better port. This is
necessary because one click often makes two joins: a password, a mod prompt, or the
full-server queue of Reskin Loader. After 60 seconds, the next join does a complete test:
we do not know how long a home router keeps the public port of an idle local port.

### 3. Join

1. Set `UnityTransport.ConnectionData.ClientBindPort` only during the call of
   `ConnectionManager.ConnectClient`, then set the earlier value again. So a later
   join, a host and the practice mode are not affected.
2. Let the game join in its normal way. The game joins one time only.
3. If the port is in use, join normally.

### 4. Report

- **Toast** for 12 seconds when the player is connected. When there are two bands:
  `Routes: 26 / 76 ms. Joined at 27 ms, saved 49 ms`. If the first port was fast:
  `Joined at 27 ms, first route was already fast`. If no port was good:
  `No fast route found, joined at 64 ms`.
- **Info toast** for 12 seconds, when there is no large difference:
  - The medians of the bands are less than 20 ms apart: `Routes: 13 / 27 ms. Small difference,
    joined at 16 ms`. The mod still selects the fastest port. The toast promises no gain,
    because we do not know if so small a difference is stable. There is no warning toast.
  - All routes are equal: `Brute Route: all routes are about 26 ms, nothing to improve`.
  - One band with a wide spread: `Brute Route: no clear difference between the routes, normal
    join`.
- **Warning toast**, when the tests failed: `Brute Route: could not test the routes, normal join`.
- Each join to a community server shows a toast. Without one, players think that the mod is
  broken.
- **Warning toast**, when the join did not keep the fast route. The mod compares the ping
  of the scoreboard with the port test after 10 seconds. (The ping of the client transport is
  not usable: it stayed at 476 ms from the level load and gave a false warning.) If it is 20 ms or more above, it looks
  again 5 seconds later. If it is still that high, the toast is:
  `Fast route lost: ping is 61 ms, expected about 26 ms. Rejoin to try again`. The mod
  forgets the port, so the next join does a complete test. If this occurs again on the
  same server: `Your router may change the route. Brute Route cannot help on this network`.
- **Position**: bottom center, above the stamina bar, and always the top layer. The website
  window of some servers opens after the join and covers the usual toast corner. The
  toast fits in the empty middle part of its footer. Clicks go through the toast.
- **Emote**, in the place of the tone icon: catJAM (animated) when the route is fast, the
  polite cat on the info toast, and the sad cat with thumbs up on each warning toast. If an image does not load, the icon stays.
- **Log**, one line for each join, and the real ping after 10 seconds in the game:

  `[brute_route] routes 26 / 61 ms, tested 2 ports (64, 29), join from port 64382`

## Hard limits

These protect the game servers. Do not relax them without R's approval.

- One port test at a time, and 20 ports at most for each join.
- 30 port tests at most for each server in 30 seconds, all joins together. Then join
  normally. A disconnect does not reset this limit.
- 10 seconds for the tests. After that, start no new port test, and join with the best
  port so far.
- No tests in the background, in the server browser, or during a game.
- Test only the server that the player joins.
- No automatic reconnect during a game.

## Where it connects to the game

Paths are in the `Puck` folder of the decompiled game code.

- **Prefix on `JoinTicketRequester.Request(EndPoint)`** (`JoinTicketRequester.cs:31`):
  holds the join, runs the tests, then calls the original method on the main thread.
- **Placeholder request**: `ConnectionManager.OnDisconnectRequested` cancels only when
  a ticket request is active. The mod puts a request that it never sends in the
  private field `request`. Cancel then works in the normal way and clears the field.
  A join continues only when its placeholder is still there, so a cancelled or
  replaced join never continues.
- **Prefix and finalizer on `ConnectionManager.ConnectClient`**: set the bind port.
- The network tests run off the main thread. Unity and game code runs on the main
  thread only.
- If the address is not an IPv4 address, or it is the match server of the player, join
  normally.

**Not covered:** a Steam link of a friend can go to a match of other players. The client
cannot see that before the join, so the port tests run. The game still
makes one real join.

**Other mods.** The mod does not patch the server browser. Reskin Loader 2.7.1 patches
the browser (also the Ping column), but not the join. Its joins use
`ServerJoinRequested`, so they get the route tests too.

Rules for the patches: exact argument types, no `PatchAll`, its own Harmony id
(`pw.r.bruteRoute`), and `UnpatchSelf` for this id only. If a method is not found, the
mod changes nothing, shows a warning toast and reports a successful start.

**A server requires the mod.** The game turns the mod on after the first, rejected
join, and joins again. The second join gets the route tests. At each disconnect the game
turns the mod off, if the player did not turn it on. The kept ports and the limits stay in
memory. If a mod does not start, the game stops the join. So this mod always reports
a successful start.

## Handshake format

One UDP packet for each message. From `SimpleConnectionLayer.cs` in
`Unity.Networking.Transport`.

| Message | Bytes |
|---|---|
| `ConnectionRequest` (send) | `55 54 50 01` `01` + 8-byte token (13 bytes) |
| `ConnectionAccept` (receive) | `55 54 50 01` `02` + the same token (13 bytes or more) |
| `Disconnect` (send) | `02` + the same token (9 bytes) |

- Use a new random token for each port.
- Ignore all other packets, for example the heartbeat (`03` + token).
- Accept replies only from the server address and port.

## Milestones

### 0. Prove it first: done on December 27, 2026

1. The server answers the handshake and accepts the disconnect.
2. A real client can join from a port that was just tested.
3. The server log shows one line for each port test: `Client disconnected (12) 0/4`. No
   pending client stays, also without `Disconnect`.
4. The same local port keeps its route: no port changed its group in 75 seconds.
5. The real join keeps the speed of the port test.

The numbers are in [research.md](research.md), "Tests of the design".

### 1. The mod: built, version 0.1.2

### 2. Tests before the release

| Test | Pass | State |
|---|---|---|
| 30 joins without and 30 with the mod, from an AT&T line to Atlanta | Slow joins: about half without, 1 or less with | Part: 4 of 6 slow without, 0 of 9 with (final build). An earlier build had 1 of 19 |
| Server with one speed | No UDP tests, and less than 1 second added | OK (local server, earlier build) |
| Cancel during the tests | Back to the menu, no join later | OK |
| Second join during the tests | Only the second server is joined | OK |
| Server offline, UDP blocked, or TCP port closed | Same result as without the mod | OK without the game |
| Missing mods, missing password | Same messages as without the mod | OK |
| Wrong password, full server | Same messages as without the mod | Open |
| A server requires the mod | The second join gets the route tests | Open |
| Join again after more than 60 seconds | A complete test | Open |
| Match server | No tests | OK (simulated match state) |
| Fast route lost | Warning after about 15 seconds | Part: no false warning on a fast route in the game (34 ms, port test 29 ms). A real lost route did not occur yet |
| Toast position and emotes | Above the website window, catJAM moves | OK, seen in the game |
| Info toast for equal routes and for a small difference | On each join | Both seen in the game. The toast on each join: open |
| Host, practice and tutorial | Not changed | Open |
| 10 clients test the local server at the same time | No lost reply, no pending client left | OK, frame time not measured |
| Another home router and another provider | The port keeps its route | Open |

## Not in the minimum

- Settings menu, and changes in the server browser.
- Automatic rejoin when the ping becomes bad.
- IPv6 and host names.
- A list of good ports on the disk. Another router or a changed route makes it wrong.

## Rules

- Do not test on a live server without the approval of its owner.
- Do not publish `research.local/` or `libs/`.
- Do not promise a lower ping for everyone in the Workshop text. The mod helps
  only players who have both fast and slow routes.
