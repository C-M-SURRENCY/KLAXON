KLAXON — PLAYTEST INSTRUCTIONS
==============================

1. STEAM P2P (WORLDWIDE — RECOMMENDED, ZERO PORT FORWARDING)
   - Make sure Steam is open & signed in on every player's PC/Mac (uses AppID 480 / Spacewar).
   - Host clicks: HOST STEAM -> enters Staging Lobby -> press F9 (or corner readout) to copy Lobby ID or send Steam Invite.
   - Friends accept Steam Invite (or paste Lobby ID -> click JOIN STEAM).
   - Customize gear in the mirror, buy supplies at the Quartermaster window, toss extra gear into the truck side crate,
     then hold [E] on the red Deploy switch beside the tailgate to roll into Sector 01!

2. DIRECT IP FALLBACK (LAN / TAILSCALE / ZEROTIER / PORT 7770 UDP)
   - Works even with Steam completely closed.
   - Host opens Title Screen -> DIRECT IP -> HOST IP (port 7770 UDP).
   - Friends enter Host IP (or Tailscale/ZeroTier IP) + port 7770 -> JOIN IP.

3. MACOS UNSIGNED APP GATEKEEPER BYPASS
   - First launch: Right-click KLAXON.app -> Open -> Open.
   - Or run in Terminal: xattr -cr KLAXON.app

Controls: WASD Move/Omni-Push | Mouse Look | Q/R Pivot Dolly | Shift Sprint/Handbrake | Ctrl Crouch | Space Jump | F Flashlight (buyable 45R, works on cart!)
          E Interact / Grab Handle | V Crew Micro-Ritual / Cart Bell | J Kalinka Russian Squat Jig (r=26m noise!)
          1-4/Scroll Inventory | LMB Use / Fire Nagant (RMB thumb-cock SA, R check cylinder, NO RELOADS!) | G Drop/Throw Junk Doorstop
          Alt (hold on dolly) Free-Look | Tab Skip Truck Intro | F7 Toggle Watchman (dev) | F9 Net Overlay
