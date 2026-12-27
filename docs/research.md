# Brute Route: research

Most tests ran on December 27, 2026, between 04:45 and 05:42 UTC (11:45 PM to
12:42 AM EST). They used test connections, not the game. "Tests of the
design" is newer and has its own time. The raw data and the scripts are in
`research.local/`.

## Summary

1. A connection gets one route and keeps it. The ports are part of the choice, so
   a new port can give a different route.
2. On AT&T, 8 of 11 tested cities have a slow route from Atlanta: about 50 ms more
   on about half of the connections.
3. With the best of 5 connections, slow connections went from 54 of 96 to 6 of 96.
4. In build 1692 a mod can select the local port and can test it before the join. This
   works in the real game.

## AT&T in 11 cities

Tests from ATL1 and ATL2 to AT&T's public speed test servers. The slow link is on
the way out of Atlanta, so these tests include it. Slow = 20 ms or more above the
fastest connection.

| City | Networks out of Atlanta (32 traces) | Slow connections | Fast | Slow | First connection slow | Best of 5 slow |
|---|---|---|---|---|---|---|
| Orlando | Arelion 17, NTT 15 | 38 of 96 | 14 ms | 63 ms | 8 of 12 | 1 of 12 |
| Atlanta | Arelion 21, NTT 11 | 50 of 96 | 1 ms | 50 ms | 5 of 12 | 0 of 12 |
| Cleveland | NTT 20, Arelion 12 | 48 of 96 | 19 ms | 67 ms | 9 of 12 | 0 of 12 |
| St. Louis | NTT 19, Arelion 13 | 40 of 96 | 19 ms | 67 ms | 7 of 12 | 1 of 12 |
| Houston | Arelion 19, NTT 13 | 51 of 96 | 26 ms | 75 ms | 6 of 12 | 2 of 12 |
| San Antonio | NTT 17, Arelion 15 | 45 of 96 | 25 ms | 72 ms | 5 of 12 | 0 of 12 |
| Las Vegas | Arelion 17, NTT 15 | 39 of 96 | 52 ms | 101 ms | 6 of 12 | 2 of 12 |
| San Diego | Arelion 17, NTT 15 | 46 of 96 | 48 ms | 98 ms | 8 of 12 | 0 of 12 |
| Dallas | GTT 22, Cogent 10 | 0 of 96 | 18 ms | - | 0 of 12 | 0 of 12 |
| New Orleans | Cogent 22, GTT 10 | 0 of 96 | 12 ms | - | 0 of 12 | 0 of 12 |
| Raleigh | GTT 19, Cogent 13 | 0 of 96 | 17 ms | - | 0 of 12 | 0 of 12 |

- In the traces, the slow part is the link from NTT to AT&T in Atlanta. Arelion,
  GTT and Cogent do not show it. A full link is likely, but not proven.
- Each best connection stayed open for about 1 minute. None became slow.
- The worst single result was Cleveland to ATL2: 62% slow.

## One AT&T line to ATL1

- 600 new TCP connections in 10 minutes: 293 slow (49%). Fast about 26 ms, slow
  about 76 ms. No connection failed.
- About half were slow in each minute. It is a constant split, not a temporary
  problem.

## Other places to ATL1

Only these had two speeds. The difference is below the 20 ms limit of the spec, so
the mod does nothing for them.

| From | Median | Slow (7 ms or more above the fastest) | Best of 5 |
|---|---|---|---|
| Stockholm | 125.8 ms | 70 of 100 | 120.2 ms |
| Chicago (other host) | 17.1 ms | 28 of 100 | 17.1 ms |
| California (other host) | 64.3 ms | 61 of 100 | 57.3 ms |

Dallas, New York, Chicago (game server), Toronto, Seattle, London, Frankfurt and
Montreal had one speed. The mod cannot help there.

## Does a port keep its route?

- 18 machines traced ATL1 and ATL2, and ATL1 and ATL2 traced back. Each port was
  traced 4 times in about 2 minutes. Every port kept its network.
- From ATL1 to the AT&T line: 14 of 24 ports always used Arelion, 10 always NTT.
  From ATL2: 15 and 9.
- The slow ports have no pattern (192 ports from Chicago), so the mod must test. It
  cannot calculate a good port.

## Home routers change the port

The server sees the public port of the router, not the local port. On the AT&T
line:

- **UDP**: the same local port got the same public port again, 3 of 3 times, for 6
  of 6 ports. This is what the mod needs.
- **TCP**: each connection got a new random public port. So TCP can show the best
  ping, but it cannot select a route.

Only one router was tested, during a few seconds, and to a different server. This
is the largest risk of the design. Milestone 0 must test it.

## How many ports?

Chance that all tested ports are slow:

| Ports | 46% slow (average of the 8 cities) | 62% slow (worst) |
|---|---|---|
| 1 | 46% | 62% |
| 3 | 10% | 24% |
| 5 | 2% | 9% |
| 8 | 0.2% | 2% |
| 12 | 0.01% | 0.3% |

With one test at a time and a stop at the first good port, the average is about 2
ports (about 3 in the worst case). No number of ports is a guarantee.

## Facts from the game code (B1692)

Paths are in the decompiled game code.

| Fact | Where |
|---|---|
| The client can bind a fixed local port. 0 = the OS selects it | `Unity.Netcode.Runtime\Unity.Netcode.Transports.UTP\UnityTransport.cs:46`, `:572` |
| `SetConnectionData` keeps `ClientBindPort` | same file, `:680` |
| A repeated request with the same token gets a new answer and makes no new connection | `Unity.Networking.Transport\Unity.Networking.Transport\SimpleConnectionLayer.cs:523` |
| The ping port is TCP with the same number as the game port | `Puck\ServerManager.cs:359`, `:603` |
| The TCP server closes an idle client after 1 second | `Puck\TCPServer.cs:31` |
| The server browser measures ping with one TCP connection. The game can get a different route | `Puck\TCPPinger.cs` |
| The join: ticket request, then connect | `Puck\ConnectionManager.cs:97`, `:108`, `:136` |

The scene file can also set `ClientBindPort`. Nobody checked that. Read the value
at run time before you change it.

## Effect on the game server

- Each port test makes one transport connection and one **pending client**. It uses
  a client id number. Without a disconnect, the server removes it after about 10
  seconds (`NetworkConfig.ClientConnectionBufferTimeout`).
- A pending client is not in `ConnectedClientsList`, so it does not use a player
  slot. It sends no join data, so it does not reach the approval code.
- The server answers one time for each frame. At 100 frames per second, one sample
  can be up to about 10 ms too high. The 10 ms margin of the spec allows for this, and a port gets 3 samples.
- One test at a time keeps the load low.
- Path MTU discovery is off by default and the game code does not turn it on. So
  the server sends no large packets during a port test. An earlier note in chat
  said that it can send 4 for each test. That was wrong.

## Tests of the design

December 27, 2026, 06:25 to 06:40 UTC, from one AT&T line to empty practice servers
on ATL1 and ATL2.

- **The slow route is a full link.** 24 ports, one request each for each round, 75
  seconds: 12 ports stayed at about 30 ms, and 12 moved between 57 and 83 ms. The slow
  ports went up and down at the same time on both servers. Only slow ports lost packets.
- **The slow route is fast for short moments.** In one series the slow ports had 27 ms for
  about 4 seconds. A check at such a moment sees one band.
- **Selection without the game:** 57 of 60 runs selected a fast port, and all 57 were fast
  again on the next test (32 ms or less). 3 runs saw one band. Median time 0.6 seconds,
  maximum 2.8 seconds.
- **Real game with Reskin Loader:** with the mod, 9 of 9 joins had 29 to 39 ms. Without
  it, 4 of 6 joins had 67 to 85 ms. A later join with the mod was slow (61 ms): it
  accepted a port at 37 ms. The limit is now lower.
- **Port order:** 3 tests with 100 sequential and 100 random ports. Neighbor ports had
  the same speed in 40 to 56% of the pairs for both, so the order does not matter.
- **After the limit changed to 10 ms:** 40 runs, 30 fast, 1 with 12 slow ports, 9 with
  one band. The link was more quiet at that time (06:42 UTC).
- **Final build (20 ports, 10 seconds, each good port confirmed):** without the game, 58
  of 60 runs selected a fast port and all 58 were fast again. 2 runs saw one band. Median
  time 1.4 seconds. In the real game, 9 of 9 joins had 30 to 40 ms (06:56 UTC). 8 of
  them did a complete test, and in 6 of these the first tested port was slow.
- **Local server:** 10 clients with 12 port tests each at the same time: 360 of 360
  replies. 20 tests without `Disconnect`: all pending clients were removed.

## Not known

- If other home routers keep the UDP port. One router was tested.
- If a firewall limits new UDP connections. 80 port tests in 19 seconds on one
  server had no problem.
- If the split is the same in the evening. All tests ran near midnight EST.
- The line of the player who reported the problem. We have one trace from it, with the same step.

## Small differences

December 27, 2026, from one line, with 12 to 40 TCP connections to an empty server in each city:

- One city had two clear groups, about 13 ms apart, with nothing between. With the earlier
  limit of 20 ms the mod joined normally. With the limit of 10 ms, 9 of 10 selections
  without the game found the two bands, and all 9 selected a fast port after 1 to 3 port
  tests. One check saw only fast connections.
- Two cities had equal routes. The times were 2 to 3 ms apart.
- Far servers (about 100 ms) had a wide spread. 12 connections do not give a clear result.

We do not know if a small difference is stable. All tests ran in one night.
