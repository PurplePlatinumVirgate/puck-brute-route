# Brute Route

A Puck client mod that tests several network routes to a server and joins on a
fast one.

**Install it from the Steam Workshop:**
[Brute Route](https://steamcommunity.com/sharedfiles/filedetails/?id=3864204042)

**Status: 0.1.1, early test version.** It works in the real game on the Atlanta servers.
The results and the open tests are in [docs/spec.md](docs/spec.md), "Milestones".

## Background

Some Puck servers in Atlanta are hosted at Vultr. Traffic from there to players leaves
through several networks (NTT, Arelion, GTT, Cogent). Each connection gets one network
route and normally keeps it.

For many AT&T players, the route through NTT is slow. We tested from Atlanta to AT&T in
11 cities. In 8 of them, about half of the connections had about 50 ms more ping. The
delay starts where NTT hands over to AT&T in Atlanta. A full link is likely, but not
proven.

Vultr has scheduled a network upgrade in Atlanta for January 19, 2027, 05:00 to 09:00 UTC
([status page](https://status.vultr.com/)). The notice does not say what will change.
Test again after it: the mod may not be necessary for these servers then.

## Intent

We do not control the link between NTT and AT&T. But the local port affects the route,
and a mod can select the local port. Without the mod, a player must rejoin until the ping
is good. The mod does this search before the join.

## Why the port changes the route

This is our explanation. We cannot see the configuration of the routers, but the traces
agree with it: each port kept its network, and different ports got different networks.

- **The routing table does not store the port.** It lists the possible paths to a
  destination. When several paths are equally good, a router can share the load between
  them. This is ECMP (equal-cost multi-path).
- **A hash selects the path.** The input is usually the source address, destination
  address, protocol, source port and destination port. The same values give the same
  path, so the router does not need to remember the connection.
- **Only the local port changes between joins.** The OS normally selects a free one (an
  ephemeral port). A new port gives a new hash input, and possibly a different path. The
  same port gives the same path, until the network changes its paths or hash settings.
- **Each direction has its own path.** The slow part is on the way from Atlanta to the
  player. The port of the player is the destination port there, so it also affects that
  direction.
- **The mod must test.** It does not know the paths or the hash settings, so it cannot
  calculate a good port.

### Routers that change the port (NAT and PAT)

The internet sees the public port that the router of the player assigns, not the local
port. The test and the join must get the same public port.

This is normally so. The router keeps the assignment while it is in use, and usually for
30 seconds or more after the last packet. The join uses the same local port and the same
server, usually a few seconds after the test. So a router that assigns random public ports
also gives the same one again.

We expect a change to be rare, but only one router was tested. Possible causes:

- A university or company network with many users on few public addresses. When the
  firewall has few free ports, it can remove idle assignments early. PAT with a small
  address pool is not a problem alone.
- Two or more internet lines, when the join leaves through a different one.
- A VPN that connects or disconnects between the test and the join.
- A firewall that closes UDP sessions early.

Then the join gets a random route, the same as without the mod. If the ping is much higher
than in the test, the mod shows "Fast route lost".

## Pros and cons

Pros:

- In the game tests to Atlanta, 9 of 9 joins with the final build got a fast route.
  Without the mod, 4 of 6 joins got a slow one.
- It is made for all community servers and all ways to join. No server requires it.
- It has no settings, and it does not test during a game.

Cons:

- It helps only players who have both fast and slow routes. Most players see no
  difference.
- Joins take longer: usually 1 to 2 seconds when there are slow routes. After 10 seconds
  it starts no new port test.
- It can fail to find a fast route. In 60 test runs, it found one 58 times.
- It cannot fix a route that becomes slow during a game. The player must rejoin.
- It does not change the ping in the server browser, which can be different from the ping
  in the game.
- The server can see each port test in its log.
- It should work on other community servers, but we have tested it on only a few servers.
  We do not know which server mods or connection limits other servers use.
- It does not run on matchmaking servers.

## Read first

1. [docs/spec.md](docs/spec.md): what to build, the limits, and the tests.
2. [docs/research.md](docs/research.md): the measurements, and the facts from the
   game code.

## Layout

- `src/Plugin.cs`: `IPuckPlugin` entry point.
- `src/JoinGate.cs`: the two patches of the join, the good ports, and the report.
- `src/RouteToast.cs`: the position of the toast and the emotes.
- `src/images/`: the emotes. See "Images".
- `src/RouteTester.cs`: the TCP check and the port tests. It does not use Unity.
- `src/RouteBands.cs`: finds the fast and the slow band.
- `src/RouteSettings.cs`: all values that control the tests.
- `tests/`: checks without the game.
- `src/BruteRoute.csproj`: build file. `PuckBuild` sets the target game build.
- `libs/B1692/`: game DLLs (gitignored, already copied on this computer).
- `research.local/`: test scripts and raw results (gitignored, contains server
  addresses). Do not publish it.
- `workshop/content/`: a Release build puts the DLL here.
- `workshop/description.txt`: the text of the Workshop page. Its facts must agree with
  this file.
- `workshop/make_preview.py`: draws `workshop/preview.png`. It needs Python and Pillow.
- `local.targets.example`: template for the copy to a local Puck install.

## Build

1. `libs/B1692/` must contain `Puck_Data/Managed/*.dll` from a Puck B1692 install.
2. Optional: copy `local.targets.example` to `local.targets` and set
   `<PuckInstall>`. Each build then copies the DLL to the game.
3. Run `dotnet build src/BruteRoute.csproj`.

The output is `bin/B1692/BruteRoute.dll`.

## Test

- `dotnet run --project tests`: checks with a fake server on this computer.
- `dotnet run --project tests -- <ip> <port> <count>`: runs the real selection against
  a server. Use an empty server only.

## Release

1. Run `dotnet build src/BruteRoute.csproj -c Release`. It puts the DLL in
   `workshop/content/B1692/`.
2. Upload with steamcmd. `workshop/brute_route.vdf` updates the public item
   3864204042. Change `changenote` first. The description in it is a copy of
   `description.txt`, with single quotes for the double quotes.
3. Add `workshop/toasts.png` on the item page. steamcmd cannot do this.

## Images

These are known internet memes. Other people made them, and no license is known. Only the
file format changed (PNG, and one sheet for the animation).

| File | Source |
|---|---|
| `catjam.png` | catJAM, https://betterttv.com/emotes/5f1b0186cf6d2144653d2970 |
| `politecat.png` | politeCat, https://7tv.app/emotes/01FR91KQA0000FCH58CJT43TE2 |
| `sadcat.png` | SadCatThumbsUp, https://7tv.app/emotes/01FB2DXY9800033EKAWRH7Q9QR |

## Install

Put the DLL at `<PuckInstall>/Plugins/brute_route/B1692/BruteRoute.dll`.

The game adds a new local plugin in the disabled state. Enable it in the Mods menu.

## License

[The Unlicense](LICENSE): the code is in the public domain. This does not include the three
emotes in `src/images/` and their copies in `workshop/toasts.png`. Other people made them. See
"Images".
