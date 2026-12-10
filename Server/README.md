# VinoAge servers

Two programs run online:

| Program | What it does | Where it comes from |
|---|---|---|
| **Backend** (`VinoAge.Backend`) | Meta sign-in, accounts, characters, saved character state | This folder, ASP.NET Core 9 |
| **Realm server** | The FishNet game server players connect to | Unity: VinoAge > Online > Build Realm Server |

## Run locally (development)

```
cd Server/VinoAge.Backend
dotnet run
```

This listens on `http://0.0.0.0:5080` and stores data in `vinoage-dev.db` (SQLite).
`appsettings.Development.json` turns on **dev login**, so the Unity editor can sign in without a Quest.

In Unity, press Play in the Login scene. With *Editor Hosts Realm* on (VinoAge > Online > Settings),
the editor runs the realm server itself, so you need nothing else.

To test two players on one PC:
1. Run VinoAge > Online > Build Realm Server (Windows, local test).
2. Start `Builds/RealmServer-Win/VinoAgeRealm.exe -batchmode -nographics -realm -port 7770`.
3. Turn *Editor Hosts Realm* off, then play in the editor and in a Quest or desktop build.

A Quest can't reach `127.0.0.1` on your PC. For headset testing, set the **Backend Url** in Online Settings to your PC's LAN IP (e.g. `http://192.168.1.20:5080`). Also set `VinoAge:RealmHost` on the backend to that IP.

## Meta setup (needed before a Quest can sign in)

1. In the Meta Developer Dashboard, create the app (or open it) and copy the **App ID** and **App Secret** from *Development > API*.
2. Under *Data Use Checkup*, request **User ID** and **User Profile** (the latter for the display name). Sign-in fails until these are approved.
3. Unity: put the App ID in VinoAge > Online > Settings > *Meta App Id*.
4. Backend: set `VinoAge__MetaAppId` and `VinoAge__MetaAppSecret` (environment variables, **never in git**).
5. To test on a headset before release, add your Meta account to a release channel, so the entitlement check passes.

## Production settings (environment variables)

| Variable | Meaning |
|---|---|
| `ASPNETCORE_ENVIRONMENT=Production` | Turns dev login off (it is only on in Development settings) |
| `ConnectionStrings__Postgres` | e.g. `Host=db;Database=vinoage;Username=vino;Password=...` |
| `VinoAge__JwtSecret` | Random, 32+ characters |
| `VinoAge__ServerKey` | Random, 16+ characters; the realm server uses the same one |
| `VinoAge__MetaAppId`, `VinoAge__MetaAppSecret` | From the Meta dashboard |
| `VinoAge__RealmHost`, `VinoAge__RealmPort` | Public address of the realm server (UDP port, default 7770) |
| `ASPNETCORE_URLS` | e.g. `http://0.0.0.0:5080`, behind an HTTPS reverse proxy (Caddy or nginx) |

Start the realm server like this:

```
./VinoAgeRealm.x86_64 -batchmode -nographics -port 7770 -backend https://api.your-domain -serverKey <ServerKey>
```

You can also pass the key as `VINO_SERVER_KEY`.

A Linux realm build needs Unity Hub > Installs > Add modules > **Linux Dedicated Server Build Support**. This PC doesn't have that module yet.

## Before going public

- **Migrations.** The database is created with `EnsureCreated`. Switch to EF Core migrations before you have real players' data.
- **HTTPS.** Run the backend behind a reverse proxy with TLS. Quest builds should only talk to `https://`.
- **Rules still run on the player's device.** Combat, loot and the bag aren't checked by the server yet, and the realm only sanity-checks saves. Moving these rules onto the server is roadmap phase 3, and must be done before launch.
