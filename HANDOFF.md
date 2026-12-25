# olcoop handoff (state as of 2026-10-06 15:40 PT)

Read this first in a new session, then CHANGELOG.md, docs/, tests/.

## Where things are
- Repo copy (source of truth): `C:\Users\atyou\Desktop\AI crap\olmodcoop` (src, docs, tests, tools, build.sh, VERSION, lib\0Harmony.dll).
- Game: `C:\Program Files (x86)\Steam\steamapps\common\Overload`. Since 0.8.0 olcoop is STANDALONE: it runs its own bundled olmod
  0.5.14 from `Overload\olcoop\` (olmod.exe, GameMod.dll, 0Harmony.dll, Mod-olcoop.dll, launchers). Logs: `Overload\olcoop\olcoop_logs\`
  (`olcoop-<date>-pid<pid>.log` per process, plus `unity.log`); 0.7.x logs were in `Overload\olcoop_logs\`.
  The bundled olmod lives in `third_party/olmod-0.5.14/` (official zip, unmodified, MIT, SHA1SUMS; committed on purpose).
- Decompiled game source (`refs/`) is NOT on the PC (game code, not redistributed). Regenerate it in the cloud workspace:
  `bash tools/decompile/build-and-run.sh` (apt-get install dotnet-sdk-8.0; builds ILSpy's decompiler engine v8.2 from GitHub
  source, since NuGet is blocked) -> readable C# in refs/cs-game, cs-firstpass, cs-unet, cs-olmod. `tools/ildump.py` (IL only)
  still works as a fallback. Build references the game's Managed DLLs + GameMod.dll staged from the game folder.

## Build + delivery rules (user is strict about these)
- Build: `./build.sh` (Mono mcs; mcs can't compile Harmony's AccessTools.FieldRef ref-returns - use FieldInfo). Version comes from
  `VERSION` ("0.11.0 alpha"). Protocol = 37 (in build.sh). Message ids used so far: 160-222 (0.7.6 extended msg 194 ObjMsg; 0.7.9 status code 4 on FNet.Status). Current build folder: build-standalone (since 0.8.0; build-alpha holds 0.7.9-0.7.20) (USER 2026-10-07: "it is still an alpha" - releases are named -alpha again from 0.7.9; build-challenge holds 0.7.8-challenge, the last "challenge"-named build).
- Verify: compile tools/VerifyPatches.cs and run it against the DLL — must report 0 problems (last: 364 patches, 0 problems, 0.10.22;
  it needs ALL of Overload_Data\Managed staged (e.g. UnityEngine.AnimationModule), not just the build references; run `mono vp.exe <dll> <Managed dir> <game dir>`).
- ONE build folder per phase: build-phase0, build-phase1, build-phase2a, build-coop-options, build-phase2b, build-online, build-challenge (0.7.0-0.7.8), build-alpha (0.7.9-0.7.20), build-standalone (current, 0.8.0+).
  Bug fixes overwrite the current phase folder with a bumped version. Never create per-fix folders. New phase = new folder, announced.
- Also install the DLL directly into the game folder (since 0.8.0: `Overload\olcoop\`) via the device bridge and verify size/mtime (user's install.bat runs proved unreliable).
- Check the `[INIT] olcoop x.y.z` line of every log before analysing a test — twice the user tested a stale version.
- Never claim success without an in-game test; mark untested builds as untested.

## GitHub publishing (same as the user's other mods)
- Repo: github.com/Blowntobytes/olcoop (renamed from olmodcoop on 2026-10-04; the local folder is still `olmodcoop`). Cloud sessions can only push to branches named `claude/...` and cannot push tags or main.
  Do NOT push anything to GitHub from a cloud session unless the user asks; main + tags are published by the user's script.
- After each build: commit `<version>: description`, tag `v<version>`, `git bundle create publish/olcoop-latest.bundle main --tags`, deliver it to
  `olmodcoop\publish\` next to Publish-ToGitHub.cmd/.ps1. The user double-clicks Publish-ToGitHub.cmd, which pushes with their own login.
- The user also edits README.md on github.com (first: commit e28d136 "Revise README for clarity and details", 2026-10-04 15:35).
  Before a release, check GitHub main for commits that aren't in the bundle (add_repo Blowntobytes/olcoop, clone, compare) and
  fast-forward local main onto them (`git fetch <clone> main && git merge --ff-only FETCH_HEAD`) - never re-author or squash them -
  so Publish-ToGitHub.cmd fast-forwards instead of offering a force-push that would delete the user's edit.
- README.md is the user's text: keep their wording ("early alpha", "joiners (up to 2)", "pickups is per instance, not per
  player yet (WIP)", start olcoop.bat IN THE GAME FOLDER). Sections required by the user: Known issues (some power-ups not showing
  up for all players; destructibles not synchronizing between all players) and Credits - the olmod team / Overload Development
  Community (https://github.com/overload-development-community/olmod) FIRST, then Blowntobytes. Update Known issues as bugs are
  fixed or found; only the user decides wording beyond that.

## Current status
- 0.4.5-world (phase 2b) installed 2026-10-03 21:50 (129536 bytes, SHA1 1241fafb…, verified), NOT tested. Folder build-phase2b.
  0.4.5 (src/olcoop/Phase2bFlow.cs): audio log pickups replicated (184), shared exits (185 J->H request, 186 H->J exit; joiner EscapeLevel blocked), teammates on automap (AutomapOn/Off mirrored).
  User asked about Steam invites (like BZMultiplayer): Steamworks.NET is in Assembly-CSharp-firstpass (SteamMatchmaking, GameLobbyJoinRequested_t, LobbyInvite_t). Proposal pending.
  0.4.4: W7 host sends player shots (msg 70) to other players (stock gate is IsMultiplayer). Runs 2-3 (0.4.2/0.4.3): joiner shot breaks buttons via host.
  0.4.3 = 0.4.2 + map key re-enabled (S4, stock ignores VIEW_MAP when IsMultiplayerActive) + host death tick runs in AUTOMAP/MENUS.
  Version shown on main menu (top-left) and CO-OP OPTIONS (since 0.4.1). 0.4.2: joiner button hits forwarded to host (msg 179), key sound on joiners.
  2b run 1 (0.4.0, 19:46-19:55): host-side button breaks, script doors, comm messages replicated correctly; joiner shots never hit host buttons.
  Host-authoritative scripts/destroyables/keys. User-reported targets: keys out of sync, destroyable buttons out of sync. Test: tests/phase2b-test.md.
- 0.3.10 installed (2026-10-03 16:58, 103936 bytes, SHA1 39ffbd8a…, verified byte-for-byte), NOT yet tested in game.
  PASSED in game: respawn countdown (0.3.9, overlay slot 1 / element type 121), player names + health bars (0.3.7).
  Run 7 (0.3.9) Hardcore: joiner "left" at 16:44:48 but the level never unloaded (frozen picture); host's first scene send (right after
  DestroyPlayersForConnection) was dropped again; 10-s retry loaded it; then panorama view = PlayerShip.DeathPaused (static) left true.
  0.3.10: no self-leave; CoopClient.AwaitLevel/AwaitTick (hello every 3 s after C5); host delays scene 1.5 s after clearing players
  (s_not_before); C1 ignores duplicate scene <6 s; S3 clears DeathPaused/m_pregame/bars/fade on every co-op OnStartLocalPlayer.
- DELIVERY GOTCHA (hit again 16:58): device_commit_files reused an earlier upload when the staged path was the same
  (outputs/rel/Mod-olcoop.dll) and wrote stale 0.3.9 bytes. Stage every release under a unique folder (outputs/rel-<version>/) and
  always read the installed file back and compare SHA1.
- Decided: host dead + spectating and the last living joiner disconnects -> level restarts (current behaviour, keep it).
- Decompiling without NuGet: `tools/ildump.py <dll> <outdir>` (pip install dnfile dncil) dumps per-type IL with resolved names into refs/ (git-ignored, never commit the output).
- 0.3.5 installed (2026-10-03 14:51). Tested 14:57-15:05 (run 3 in tests/coop-options-results.md): user says mostly working; respawn camera and host spectate camera both behaved, no camera errors.
  - 0.3.4: spectate camera drives Camera.main, re-attaches every frame, clears PlayerShip.DeathPaused, `[SPECT]` logging.
  - 0.3.5: fixes camera destroyed on respawn (rig destroyed with Camera.main still parented -> thousands of NREs in
    PlayerShip.AddCameraSway / GameManager.LateUpdate on the joiner). Camera returned to c_cam_controller before rig destroyed.
- Open bugs to check on next run:
  1. Host death in SPECTATE: host view "froze" (game kept running). Expect fixed by 0.3.4; confirm via [SPECT] lines.
  2. Joiner camera broken after RESPAWN (0.3.3). Expect fixed by 0.3.5.
  3. (Answered in run 3: the wipe came from the joiner disconnecting, not dying. Decide whether a disconnect should trigger a wipe.) Old note, 14:51 run: "level reset scheduled: TEAM WIPED" 40 s after host died in SPECTATE — verify the joiner really died.
  4. After host death almost no robots active near the joiner (robot relevance seems host-centric; remote ship seg=0 in dumps).
- Pending optimisation (agreed, not done): FriendlyFireRules.IgnoreOwner runs on every Projectile.Fire; skip when FF off
  (clear pairs once on OFF->ON) and only reset when a pooled projectile's owner changed.
- Later phases (not started): joiner loadout sync (msg 170/P15, ammo weapons/missiles don't hurt robots), doors/switches/pickups,
  objectives (reactor, exit with all players, exit while host spectates), melee damage routing, chunk union P13.

## 0.4.6 status (2026-10-03) — installed, UNTESTED
- Installed DLL SHA1 f6de7c7d9b04c2377f971f683a5d6224d0c4d7ed (verified in game folder + build-phase2b). Protocol 9. Tag v0.4.6.
- Exit regroup: host moves all ships next to the exit trigger-er, Exit msg 186 carries pose, joiner plays same Exit/Teleport sequence.
- Lockdown regroup: ScriptLockdownMaster/Boss on host -> CoopFlow.HostLockdown teleports others (>25u) next to last trigger ship (10 s) or nearest; msg 187.
- ScriptLockdownBoss removed from HostOnly (Goliath run on 0.4.5 showed it host-only; exit sync fired 22:16:57).
- CHANGELOG/BUILDS/tests updated for 0.4.6 (docs-only commit, DLL unchanged). Awaiting user tests: exit both orders, lockdown while apart, Goliath exit.

## 0.4.7 status (2026-10-03 22:52) - installed, UNTESTED
- Installed SHA1 892331e1d856ae50dc614c40c6d0f17d1925c750 (136704 bytes), verified in game folder + build-phase2b. Protocol 10. Tag v0.4.7.
- Lockdown regroup: no distance limit (user requirement: anyone anywhere goes into the locked room).
- F14: joiner skips Client.ReconcileServerPlayerState while gameplay state is EXIT (exit flight was dragged back by host corrections).
- Host status 188 (1 = DoneLevel Escaped, 2 = LoadLevel) -> CoopStatus banner on overlay slot 3 (element type 122); status 2 also starts
  CoopClient.AwaitLevel. Banner visibility during EXIT / over the fade is unverified.
- Build env in cloud: apt-get install mono-mcs mono-runtime; stage the game's Managed DLLs + GameMod.dll; `bash build.sh`.

## 0.4.8 status (2026-10-03 23:10) - installed, UNTESTED
- Installed SHA1 7253c54470c90db5bc9a8ba4eaf3d4d43ba4147c (138752 bytes), verified in game folder + build-phase2b. Protocol 10. Tag v0.4.8.
- 0.4.7 run (23:00): exit flight fixed (user), status line + next-level hand-off worked, lockdown regroup moved the joiner.
- CoopHost.FindNear = TryAround (12 close offsets) then TrySegments (BFS over portals from the anchor's segment, depth <= 4, no door
  portals, segment centre with 1.6u room). Used for joiner spawn near the host and for lockdown/exit regroup (SpotNear).

## 0.4.9 status (2026-10-03 23:25) - installed, UNTESTED
- Installed SHA1 93d77bb256f54ee5556dd47e2734584631f932df (139776 bytes), verified in game folder + build-phase2b. Protocol 10. Tag v0.4.9. 147 patches, 0 problems.
- 0.4.8 passed the user's run (spawn near host at checkpoint, lockdown, exit, next level).
- F17: joiner skips GameplayManager.ExitSequenceFrame once waiting (CoopFlow.Waiting), holds UIManager.SetScreenFade(1) and zeroes ship
  velocity. ResetForLevel clears the fade if the joiner was waiting. Check: next level must not stay black.

## 0.4.10 status (2026-10-04 06:52) - installed, UNTESTED
- Installed SHA1 928e31d34c2a34fabaa223e67a7708b302730635 (141312 bytes), verified in game folder + build-phase2b. Protocol 10. Tag v0.4.10. 147 patches, 0 problems.
- 0.4.9 3-player run: joiners stacked on one spot (spawn, respawn, lockdown, exit) -> stuck / stalled exit. F17 black hold worked (joiner 1).
- CoopHost.SpawnOk now rejects spots within 2.4 u of a living ship (except CoopHost.IgnoreShip, the ship being placed) or a spot reserved
  in the last 3 s. TrySegments: same check, tight tier (1.0 u room) as fallback. CoopFlow.SpotNear returns false instead of a blind spot;
  Regroup then leaves the ship (exit msg with pos zero), HostPlaceSelfForExit leaves the host.
- Still to confirm: that the "only spin" control loss was the overlap (if it recurs without overlapping spawns, look at input/reconcile).

## A/B test (2026-10-04 07:07)
- 0.4.9 rebuilt from tag v0.4.9 installed in the game folder only (SHA1 e375d85a197de85aed85e9bd16aa5e5e75577cd7, 139776 bytes) to test the
  0.4.10 "every ship can only rotate, not move" report. build-phase2b still holds 0.4.10. Reinstall the A/B winner afterwards.
- A/B RESULT (07:10): 0.4.9 froze too, even host alone in sp_outer_02. Cause is NOT the mod: the pilot profile changed from OBSERVERB2B
  (host in every run up to 06:45) to TESTEE (06:55 on). Controls load per pilot (testee.xconfigmod; its stored device list is
  Tetherscript/3Dconnexion/Generic USB - not plugged-in hardware), so TESTEE has no working thrust bindings on this PC. The 06:33 run's
  "second joiner could only spin" was the joiner using TESTEE. 0.4.10 reinstalled (SHA1 928e31d3...). Use the same pilot (with working
  bindings) in every window; worth a launcher check that warns when a pilot has no thrust binding.

## 0.4.11 status (2026-10-04 07:34) - installed, UNTESTED
- Installed SHA1 34f2b0079740ce03a8fbaec4f21cf0113bdc1f5a (151040 bytes), verified in game folder + build-phase2b. Protocol 11. Tag v0.4.11. 153 patches, 0 problems.
- CoopHost.InTrigger: OverlapSphere 2.5 u, Collide; rejects TriggerBase/DoorExit/AlienWarp volumes (AvoidTriggers, default on).
- CoopHost.TryLane: exit regroup spots 4/7/10/13/16/20 u behind the anchor (LOS, 1.0 u room, occupancy, no trigger check).
- src/olcoop/Phase4Combat.cs: M1 transpiler on Robot.ApplyClawImpulse/ApplyDetonatorImpulse/ApplyChargerImpulse (1 ldsfld
  GameManager.m_player_ship each, the ApplyDamage receiver) -> MeleeVictim(robot) = target_rigidbody's PlayerShip. Log [COMBAT] melee.
- Loadout: msg 170 J->H sent 1 s after the joiner's OnStartLocalPlayer; host applies weapon/missile levels, picked-up flags, ammo,
  missile ammo, energy, current weapon/missile to its copy. Ammo/energy then follow stock server sync (Player.Update RpcSetAmmo/Energy).
  Log [COMBAT] joiner: sent loadout / host: applied loadout. Not covered: boost/headlight unlocks; loadout on later respawns (D9 keeps ammo).

## 0.4.12 status (2026-10-04 07:46) - installed, UNTESTED (0.4.11 replaced before testing)
- Installed SHA1 b8a488f4c515e014dff22a6885c82c4d83262f51 (152576 bytes), verified in game folder + build-phase2b. Protocol 12. Tag v0.4.12. 153 patches, 0 problems.
- Loadout msg 170 now also carries the 12 Player.m_unlock_* ship upgrades. Boost needs m_unlock_boost
  (FixedUpdateProcessControlsInternal); the host's copy only boosts, and Player.Update only sends RpcSetBoosting, with it.
  Remote boost flames: PlayerShip.Update -> UpdateThrusters (m_remote_player) scales thrusters while m_boosting.

## 0.4.13 status (2026-10-04 07:56) - installed, UNTESTED
- Installed SHA1 a933e31db7d168c026f8663374caf4f8ccd83831 (157184 bytes), verified in game folder + build-phase2b. Protocol 12. Tag v0.4.13. 160 patches, 0 problems.
- olmod SNIPER PACKETS are active in co-op (client-side shots + client-owned ammo/energy; server rate-checks shots). K1 advances
  NetworkMatch.m_match_elapsed_seconds in co-op (its burst-check clock). Earlier notes that ammo/energy are host-pushed via
  Player.Update RPCs are wrong under sniper packets (olmod DisableRpcSetAmmo/Energy for "sniper" clients).
- olmod MPTweaksOnLoadoutDataMessage throws KeyNotFoundException on the host for each joiner (ClientModifiersValid) - not ours, watch it.
- X1: IgnoreCollision between all player ship colliders on ExitSequenceStart/TeleportSequenceStart (all peers).
- Loadout carry-over: joiner captures its loadout when the exit flight ends (CoopFlow.Waiting) and re-applies it 1 s after the next
  level's OnStartLocalPlayer, before sending msg 170. In memory only.
- Diagnostics: [COMBAT] joiner: local loadout now ... (on change, 1 Hz poll); host: unlocked missile/+ammo/unlock weapon/selected missile.
- User asked (07:52): joiners should get the end-of-level stats + upgrade screen like the host. Not started; needs the post-level menu
  flow on joiners (stock DoneLevel(Escaped) path) with "continue" replaced by waiting for the host's next level.

## 0.4.14 status (2026-10-04 08:23) - installed, UNTESTED
- Installed SHA1 99f1794354a3f01fea68c3446be8b8e149c49d10 (158720 bytes), verified in game folder + build-phase2b. Protocol 13. Tag v0.4.14. 161 patches, 0 problems.
- 0.4.13 run: olmod drops gone (0), carry-over works; Devastator: unlock reached joiner, missile ammo didn't.
- D2 (Player.AddMissileAmmo, host, remote player): delta -> msg 174 MissileGrant to that joiner; joiner adds it (clamped to
  GetMaxMissileAmmo) and unlocks the missile if still LOCKED. Watch for double-adding if olmod's own path ever starts delivering.
- Carry-over now Merge(): levels/picked-up/upgrades = max; counts/energy/selection = carried.
- Not checked yet: weapon pickups (UnlockWeapon -> RpcUnlockWeaponClient) and ammo/energy pickups on joiners under olmod sniper.

## 0.4.15 status (2026-10-04 09:28) - installed, UNTESTED
- Installed SHA1 94f904c861f1dd6b67318166daef92979a1789cf (160768 bytes), verified in game folder + build-phase2b. Protocol 13. Tag v0.4.15. 162 patches, 0 problems.
- 0.4.14 tested OK (Devastator, melee, missile pickups, no drops).
- Joiner end-of-level screens (src/olcoop/Phase5PostLevel.cs): F6 now lets joiner EscapeLevel run (PostLevel.Begin) -> stock
  DoneLevel(Escaped) -> LEVEL_RESULTS/UPGRADE_MENU/briefing. P1 prefix on MenuManager.PlayGameUpdate holds the joiner (unless C1 set
  PostLevel.AllowPlay), captures the loadout (after upgrades), shows the status line, then loads the pending host scene via
  NetworkManager.LoadScene (C1) or asks for it (CoopClient.AwaitLevel). C1 defers the host's scene while PostLevel.InMenus.
- Risks to watch: host messages arriving while the joiner is in menus after its own DoneLevel (netcode OFF there); joiner XP/upgrade
  points (host-side pickups; SyncVar m_upgrade_points); last level of the campaign (VICTORY/credits path not handled).

## 0.4.16 status (2026-10-04 09:53) - installed, UNTESTED
- Installed SHA1 78bcf2c61ac20ae87cac0df6646be26a9a138627 (161280 bytes), verified in game folder + build-phase2b. Protocol 13. Tag v0.4.16. 163 patches, 0 problems.
- 0.4.15: joiner end-of-level screens + upgrades worked; the hand-off to the host's next level failed.
- P2: joiner registers a no-op handler for UNET msg 36 (NotReady). Without it UNET aborts the batch and the scene messages behind it
  (SendScene: NotReady, 172, 171, 48, 49) are lost. This was also the "dropped first scene message" in 0.3.9/0.3.10 Hardcore restarts.
- PostLevel.Gate calls CoopClient.AwaitTick every frame while waiting (S2 tick is GameplayManager.Update, not running in menus).

## 0.4.17 status (2026-10-04 10:10) - installed, UNTESTED
- Installed SHA1 242608cae1086fb475720c1ae87638c827a2aabd (162304 bytes), verified in game folder + build-phase2b. Protocol 13. Tag v0.4.17. 163 patches, 0 problems.
- PostLevel.DeadJoinerExit (CoopFlow.OnExit / Tick when !LocalAlive): Spectate.Stop, GameplayManager.EscapeLevel -> end screens.
  Falls back to ShowWaiting on an exception.
- PostLevel.ShouldDefer only defers while MenuManager.m_menu_state is an end-of-level screen (LEVEL_RESULTS, STATS, UPGRADE_MENU,
  SAVE_MENU, SAVE_ERROR, DEBRIEF, LEVEL_BRIEFING, BRIEFING, ENTITY_BRIEFING, MISSION_COMPLETE); otherwise captures the loadout and loads.
- Open question: why joiner 9580's menus went to MAIN_MENU after LEVEL_RESULTS at 10:05:14 (user action or stock flow).

## 0.4.18 status (2026-10-04 10:22) - installed, UNTESTED
- Installed SHA1 8477c44eee917d9ace6e0ac05122dee3e33c5870 (162816 bytes), verified in game folder + build-phase2b. Protocol 13. Tag v0.4.18. 164 patches, 0 problems.
- DeadJoinerExit: Spectate.Stop, DeathPaused=false, CoopHud.ClearRespawn + ClearOverlayElement(1), SetScreenFade(0),
  MenuManager.RecoverFromDeathMenu(false,false) (reflection), then EscapeLevel. P3: MenuManager.Update prefix keeps DeathPaused off
  while PostLevel.Active.

## 0.4.19 status (2026-10-04 10:55) - installed, UNTESTED
- Installed SHA1 beaed599a6394ee8faee72fd39b2b4330b3f94b5 (168448 bytes), verified in game folder + build-phase2b. Protocol 14. Tag v0.4.19. 164 patches, 0 problems.
- 10:44 run (0.4.18, hardcore): host died 10:45:52 (reset scheduled), joiner exited 10:45:56; host took the old dead path (EscapeLevel
  without flight), log stops at MENUS - frozen menus (DeathPaused), user restarted the host.
- Exit revive (CoopFlow): Regroup queues dead/dying ships (QueueRevive) instead of skipping them; OnExitRequest with a dead host
  sends the exit and queues the host. CoopFlow.HostTick (F11, host, every frame): m_dead ship -> SpotNear lane spot ->
  CoopDeath.RespawnAt (Server.RespawnPlayer); once alive: host -> ExitSequenceStart/TeleportSequenceStart, joiner -> Exit PoseMsg.
  8 s timeout -> old path (host: PostLevel.ClearDeathForMenus("host") + EscapeLevel; joiner: Exit with pos zero).
- Joiner OnExit while dead: pending exit, waits up to 3 s for the respawn, then DeadJoinerExit. OnExit also cancels a pending
  hardcore leave (CoopDeath.CancelLeave). Host SendExit -> CoopDeath.CancelForExit (ExitInProgress: no timers, no restart).
- Ready check: FNet.Ready=189 (J->H). Joiner PostLevel.ReadyTick (from P3, MenuManager.Update) sends every 3 s while at the PLAY_GAME
  gate, in MAIN_MENU after the level, or holding black (CoopFlow.Waiting). Host HostReady: Begin on DoneLevel(Escaped) (F15), Gate in
  MenuManager.PlayGameUpdate (P1) holds until all verified connected joiners are ready, banner on overlay slot 3; End on LoadLevel (F16)
  or MAIN_MENU. No timeout (user: host must not continue without them).
- Known race: hardcore death, joiner leaves for the restart 2 s after the death message; an exit 2-4 s after a death can come too late.

## 0.4.20 status (2026-10-04 11:30) - installed, UNTESTED
- Installed SHA1 e3ffaa408b93bc01b754c3209a41826437fc5f13 (169984 bytes), verified in game folder + build-phase2b. Protocol 14. Tag v0.4.20. 164 patches, 0 problems.
- User-confirmed working (11:05-11:18 runs): joiner Devastator, Shredder/claw melee, exit line-up, boss lockdown on entry, lockdown pull
  from far away, status lines after the exit, teammate maps, switching the spectated player.
- Spectate lighting (user: spectators darker, no headlights from the live player): Spectate.BoostLights sets the followed ship's
  c_lights (0-2 headlights, 3 fill/boost, 4 thunderbolt) to LightRenderMode.ForcePixel, restored on switch/stop; Viewer damage
  blur/overbright cleared each tick. [SPECT] lines log headlightsOn/unlock/pixelLightCount and each light's enabled/intensity/mode
  (on follow and every 15 s) - check them if still dark (e.g. headlightsOn=False on the spectator's copy = headlight state not synced).
- Open: revived/respawned ships log headlights=False after respawn (state not restored on remote copies).

## 0.5.0 status (2026-10-04 12:17) - installed, UNTESTED. New phase "online", build folder build-online
- Installed SHA1 915b3c4308ca8f9bdd8e7e7d54b8d213f1269568 (196608 bytes), verified in game folder + build-online. Protocol 15.
  Tag v0.5.0. 177 patches, 0 problems. olcoop.bat also installed in the game folder. Friend zip dist/olcoop-0.5.0-online.zip
  (SHA1 4d78f57ffdfc75204a5ce5f671a1f41bc316d8d4).
- 11:32 run (0.4.20): [SPECT] showed headlightsOn=False on the spectator's copy of the live ship -> Phase6Lights.cs: state sync
  (190 J->H own state, 191 H->J every ship, 1 Hz + on change), set via ToggleHeadlights only when different; stock
  RpcToggleHeadlights ignored in co-op. Stock: host's own toggles never sent; RpcToggleHeadlights dropped unless InGameplay.
- Steam transport (Phase7Steam.cs): SteamConnection : NetworkConnection, TransportSend -> SteamNetworking.SendP2PPacket (bytes +
  trailing channel byte, Steam channel 0; reliable UNET channels or >1200 B -> k_EP2PSendReliable, else UnreliableNoDelay).
  Pump in Overload.NetworkManager.Update prefix: ReadP2PPacket -> TransportReceive. Host: AddExternalConnection (conn ids from 20,
  hostId = NetworkServer.serverHostId so isConnected is true), packets that arrive before the server runs are queued. Joiner:
  Client.m_network_client = new NetworkClient(conn) (starts connected), Client.RegisterHandlers, InvokeHandlerNoData(Connect);
  FlushChannels every frame (NetworkClient.Update returns early with no transport host). NetworkConnection.Disconnect prefixed for
  Steam conns. P2PSessionRequest accepted for lobby members/friends only.
- Lobby/invites: CreateLobby(FriendsOnly, 4), lobby data olcoop=<version>; rich presence connect=+connect_lobby <id>.
  InviteUserToLobby from the CO-OP screen; GameLobbyJoinRequested -> JoinLobby -> LobbyEnter -> owner -> CoopConfig.SetJoinSteam.
  Version mismatch (lobby data) refused before connecting.
- Runtime role (CoopCore.cs): SetHost / SetJoinSteam / SetJoinIp / ClearRole; command line still works.
- CO-OP screen (Phase7Menus.cs): MenuState 121, UIElementType 123, main menu button id 40 drawn after OVERLOAD ON DISCORD
  (transpiler on DrawMainMenu, x=+500). Joiner MenuTick also runs on this screen.
- Scene skip: MenuManager.ChangeMenuState prefix. PROLOGUE/BRIEFING/INTRO/INTRO_ALIEN/INTRO_REVIVAL/ENTITY_BRIEFING -> set
  m_menu_state to that scene, call GoToNextBriefing, restore (depth guard 12). DEBRIEF -> LEVEL_RESULTS unless IsLastLevel.
- READY UP: transpiler on UIElement.DrawLevelBriefing after Loc.LS("PLAY"/"BEGIN SIMULATION").
- Not testable on one PC: Steam P2P needs two Steam accounts. Same-PC tests keep using olcoop-host.bat / olcoop-join.bat (IP).
- Known limits: the CO-OP screen is the game's own menu (works in VR); a Steam invite accepted while the game is closed starts
  Overload without olmod (start olcoop.bat first); the Steam overlay invite only works if the overlay attaches to the olmod-launched game.

## 0.5.1 status (2026-10-04 13:52) - installed, UNTESTED
- Installed SHA1 b4e991e33f55cf813f2e4579d4b8e2a59e0c4e6e (202752 bytes), verified in game folder + build-online. Protocol 16.
  Tag v0.5.1. 182 patches, 0 problems (tools/VerifyPatches.cs now also accepts OlmodTarget "game:<Type>:<Method>").
  Friend zip dist/olcoop-0.5.1-online.zip (SHA1 aa3900609d6b40c380bf683ec8bd5d58aeed614c).
- First internet run (0.5.0, 12:31-13:06): user BlownToBits (C: PC) hosted, PeetzaGuest (D: PC) joined via invite; route direct
  (relay=0). Then roles swapped. Host log 12:31 stops at 12:50:46 with no disconnect line. The D: PC crashed 12:51:10:
  access violation in steam_api64 SteamAPI_RunCallbacks (null interface = Steam API already shut down / unusable).
  Overload.Steam.Initialize starts a System.Timers.Timer (1 s) whose CallbackTimerTick calls SteamAPI.RunCallbacks on a worker
  thread, in parallel with SteamManager.Update on the main thread -> ST4 skips it. ST3: SteamManager.OnDestroy prefix sends BYE
  and sets SteamLink.ShuttingDown (Pump stops).
- Liveness: Steam P2P channel 1, 1-byte PING (1/s, also to joiners queued while the host is in menus) and BYE (reliable).
  Any packet refreshes last-heard; 20 s silence -> host DropServerConn (stock Server.OnDisconnect removes the ship for all),
  joiner HostGone (stock client disconnect -> main menu, Client.Disconnect, leave lobby, ClearRole). A >2 s gap in our own
  Pump calls (level load) resets the timers.
- Boost (Phase6Lights.cs CoopBoost): 192 J->H own m_boosting (unreliable, on change + 1 Hz), 193 H->J every ship. Non-local
  copies: PlayerShip.Update prefix applies the owner's state (UpdateBoostLoop / BoostStopped like RpcSetBoosting), host keeps it
  after FixedUpdateProcessControlsInternal; stock RpcSetBoosting ignored for ships we have a state for. [BOOST] log lines
  (first 6 changes per ship).
- Repo renamed to github.com/Blowntobytes/olcoop. Bundle is now publish/olcoop-latest.bundle (the old
  olmodcoop-latest.bundle in the user's publish folder is obsolete).

## 0.5.2 status (2026-10-04 14:13) - installed, UNTESTED
- Installed SHA1 89e80ff79bb7d88f4bb6639234191fa9a5ff20d2 (206336 bytes), verified in game folder + build-online. Protocol 16
  (handshake also compares the full version). Tag v0.5.2. 186 patches, 0 problems. Friend zip dist/olcoop-0.5.2-online.zip
  (SHA1 034791ec7453313f1d4844c37454655d4ece2689).
- 13:33 run (user host): joiner quit to menu at 13:37:29 and was re-verified at once (CoopClient.MenuTick rejoin); joiner closed
  the game 13:38:02 -> host got BYE and dropped conn 20 (works). Only "boost off" ever logged for every ship.
- Stock Client.OnDisconnectMsg -> Player.ExitMultiplayerToMainMenu -> SwitchToMenu(MP_MENU=61): wrong for co-op. C2d is now a
  prefix that replaces it for welcomed joiners with SteamLink.ReturnToMainMenu (PostLevel.Reset, CoopStatus.Clear, Spectate.Stop,
  DoneLevel(Quit) + SwitchToMenu(MAIN_MENU) if in a level, else ChangeMenuState(MAIN_MENU)). HostGone uses it too.
- ST2 (Steam NetworkConnection.Disconnect) sends BYE before closing; stock host quit (Server.DisconnectAllRemoteClients) and joiner
  quit (Client.Disconnect) from the PAUSE_MENU state end the session (ST6/ST7 -> SessionEnd.Leave: SteamLink.Leave + ClearRole).
- Esc menu item id 30 (PM1 transpiler after the QUIT TO MAIN MENU item, position local by ref, +62); PM2 maps it to selection 10
  so the stock quit flow + ARE YOU SURE? runs.
- Boost owner side: FixedUpdateProcessControlsInternal postfix latches m_boosting for the local ship (not while resimulating);
  owner state = latch || m_boosting || (USE_BOOST pressed && m_unlock_boost && overheat <= 0). Report 192 is now reliable.
- Installer (14:20): install.bat calls find-overload.ps1 (registry SteamPath/InstallPath -> libraryfolders.vdf paths, plus
  <drive>:\SteamLibrary, Steam, Program Files (x86)\Steam, Program Files\Steam, Games\Steam, Games\SteamLibrary, Games on every
  drive; Overload.exe required, olmod.exe preferred). Not run on Windows yet (no PowerShell in the cloud workspace).

## 0.5.3 status (2026-10-04 14:20) - installed, UNTESTED
- Installed SHA1 af2212f147cd23342fc99b6841fe4e85f1070bb2 (207360 bytes), verified in game folder + build-online. Protocol 16.
  Tag v0.5.3. 186 patches, 0 problems. Friend zip dist/olcoop-0.5.3-online.zip (SHA1 4d2176e21ef871c4c90984f848221fe3e72ecee6).
- 14:04 run (0.5.2, both logs supplied by the user): "[UI] LEAVE SESSION chosen" x9 / "STOP HOSTING chosen" x4, nothing else.
  PausedUpdate calls UIManager.MouseSelectUpdate() before its switch, which puts the mouse-hovered id (30) back, so the redirect
  to 10 never reached case 10. PM2 is now a prefix that runs MouseSelectUpdate itself and, on our item, calls
  SessionEnd.LeaveNow (ReturnToMainMenu while co-op is active -> SteamLink.Leave -> DisconnectAllRemoteClients / Client.Disconnect
  -> ClearRole) and skips PausedUpdate that frame.
- Boost: host log "my boost ON (flag=True button=True ...)" and joiner log "netId=2 boost ON (host)" - the state now flows.
  Visual confirmation still pending (the joiner was dead/spectating at the time).
- ReturnToMainMenu clears m_dead/m_dying on the local ship (14:08: PlayerHasDied -> DoneLevel(Died) after the host left).

## 0.5.4 status (2026-10-04 14:38) - installed, UNTESTED
- Installed SHA1 584874ccbd9f919d33e998065baf3dc74fc81cbf (207872 bytes), verified in game folder + build-online. Protocol 16.
  Tag v0.5.4. 186 patches, 0 problems. Friend zip dist/olcoop-0.5.4-online.zip (SHA1 3a14569daed6a22328812d7b60373e8f6b070bd3).
- 14:16 run (0.5.3, both logs): user confirmed LEAVE SESSION / STOP HOSTING work. Joiner left 14:20:01; host dropped it 14:20:15
  via P2PSessionConnectFail (error 4), not the BYE: CloseP2PSessionWithUser right after the reliable BYE discards it. Now
  SteamLink.CloseLater (2 s, skipped if the peer is in use again) everywhere; BYE sent reliable + unreliable.
- Rejoin 14:20:26: "lost the host: no packets for 20 s" 10 ms after connecting - s_last_heard kept the old session's time.
  ClientConnect / ServerConn now reset it.
- Boost: [BOOST] ON/off reached the other side both ways, still no flames. IL: PlayerShip.Update calls UpdateThrusters (thruster
  flame scale, +1.75 when m_boosting) only if c_player.m_remote_player && !m_pregame. m_remote_player is set by
  Player.PrepareForMP (NetworkSpawnPlayer, MP only). LT8 (PlayerShip.Update prefix, non-local ships in co-op) sets
  m_remote_player = true, m_pregame = false, logs once per ship. m_remote_player has no other reader in PlayerShip.

## 0.5.5 status (2026-10-04 15:55) - installed, UNTESTED (0.5.4 was never tested; its items are still open)
- Installed SHA1 a3cdcdb4980029a5fa9c343f8a429cc1acd42cff (210432 bytes), verified in game folder + build-online. Protocol 17.
  Tag v0.5.5. 189 patches, 0 problems. Friend zip dist/olcoop-0.5.5-online.zip (SHA1 46a8dee0201342e43ea20592531990d57e9d53f2).
- Objective counters (src/olcoop/Phase8Objectives.cs). IL: UIElement.DrawHUD -> DrawHUDScoreInfo draws, for
  LevelCustomInfo.Objective == DESTROY_BOTS (1), CustomCount - GameplayManager.m_total_robots_killed ("OPERATORS"); DrawHUD draws
  CustomCount for ALIEN_WARP (3) ("CORES REMAINING"). m_total_robots_killed only grows in AddStatsRobotKilled (where the robot dies =
  host); CustomCount-- in AlienPower.OnCollisionEnter. Enum: NORMAL 0, DESTROY_BOTS 1, SECURE_CRASH 2, ALIEN_WARP 3, LEVEL_16 4,
  TRAINING 5. OB1 (GameplayManager.Update postfix, host): msg 194 ObjMsg {killed, custom, objective} on change + 1 Hz to verified
  joiners. OB2 (UIElement.DrawHUD prefix/finalizer, joiner): swaps in the host values only while DrawHUD runs, if a 194 arrived
  in the last 5 s (joiner stats untouched). [OBJ] log lines (host on change; joiner with its local values for comparison).
- Already fine (checked): ScriptOnRobotKills is host-only and its links (ScriptObjectiveMessage popups) replay on joiners;
  boss/reactor escape (MustEscape/EscapeTimer) reached joiners in the 0.4.6 and 0.4.10 runs (joiner logs show the host's timer).
  ScriptLevel1 (kill counts + "near the surface" checks on m_player_ship = host's ship only) stays host-only.
- Icon: art/olcoop.ico (16-256 px, olmod-style pixel art, black + orange "OL / COOP"; art/make_icon.py regenerates it).
  install.bat copies it to the game folder and creates olcoop.lnk (Desktop + game folder, target olcoop.bat, WScript.Shell via
  PowerShell); uninstall.bat removes both. Not run on Windows yet. The user's own game folder got olcoop.ico copied by the bridge
  but no shortcut (no shell on the PC): rerun install.bat from build-online or the zip to get it.
- Installer sources are now tracked in dist/ (install.bat, uninstall.bat, olcoop*.bat, find-overload.ps1, README.txt, olcoop.ico);
  build-online holds the same files plus the DLL. Edit dist/ and copy to build-online (or the reverse) - keep them identical.
- README: Known issues + Credits added on top of the user's GitHub edit e28d136 (fast-forwarded into local main).

## 0.5.6 status (2026-10-04 17:00) - installed, UNTESTED (0.5.4/0.5.5 items still open)
- Installed SHA1 f57efec9683dbc20cfb2e3183826ff6e214cc905 (217088 bytes), verified in game folder + build-online. Protocol 17 (no wire change; the handshake still
  needs the same full version). Tag v0.5.6. 195 patches, 0 problems. Friend zip dist/olcoop-0.5.6-online.zip (SHA1 310ec4142566e2b77ea1ef56461d70246bf6a340).
- User (16:16): the HUD shows olmod's MP PvP scoreboard in co-op. IL: UIElement.DrawHUD calls DrawHUDScoreInfo unless
  GameplayManager.ShowMpScoreboard (held key -> DrawMpScoreboardRaw); DrawHUDScoreInfo draws the MP block (match time, ping,
  anarchy/team mini scoreboard; olmod MPScoreboards prefix by MatchMode) when IsMultiplayerActive, else the SP block (bars,
  DESTROYED / OPERATORS for Objective 1, with the OB2 team values). OB4 (Phase8Objectives.cs): DrawHUDScoreInfo prefix
  (Priority.First) clears IsMultiplayerActive in co-op, finalizer restores. The held-key full scoreboard is still the PvP one.
  A SCORE line, if drawn, is the local player's own score (joiners' kills happen on the host) - host-sent scores if needed.
- Key report (16:30): "Ymir Outpost: the security key does not exist". Ymir = sp_outer_01 (Objective DESTROY_BOTS, count 40).
  15:07 run (0.5.4, host log pid1920): first key picked up 15:13:29 (ScriptDeactivateObject 13 = ScriptOnPickup chain, team level 1);
  the second key's ScriptOnPickup (-> ScriptActivateObject) never fired. Not a team-key bug: ApplyKeys raises every copy to the team
  level, AddKey then increments from it.
- Static scan (tools/levelscan.py, UnityPy + TypeTreeGeneratorAPI on Overload_Data/levelN; scene index -> name from
  globalgamemanagers BuildSettings: 5 sp_outer_02, 7 outer_03, 8 outer_04, 11-14 titan_06-09, 21 outer_05, 22 outer_01, 25 secret_01,
  26 titan_10, 27-28 inner_11-12, 29 alien_14, 30 alien_13, 31-32 alien_15-16): every key in all 17 levels is a placed Item
  (m_type 25, m_amount 1) with NetworkIdentity + SmoothSync, inactive in the file (UNET scene object, activated by
  NetworkServer.SpawnObjects in Server.OnSceneLoad like every pickup), under <scene>/_container_placed_entities/ITEM, parents
  active; watched only by ScriptOnPickup. Alien levels and sp_secret_01 have no keys. Objectives: outer_01 = 1, inner_12 = 2,
  alien_13/14/15 = 3, alien_16 = 4, rest 0. Ymir keys: #3020 at (10,-24,38) near secret wall omwall18a#507 (unlocked by
  switch_onetime#160 -> ScriptOnDestroy#4741 -> ScriptDoorUnlock#5599); #2593 at (-1,-93,104) near secret wall omwall19a#2788
  (no unlock script; secret doors open on collision, DoorAnimating.OnCollisionEnter -> OpenDoor). Placement is not the difference.
- Checked and ruled out: olmod UpdateDynamicManager_AddItem prefix (destroys items with netId 0 while IsMultiplayerActive - the
  host is a UNET server at scene load, netServer=True, so placed items have netIds), MPClassic MaybeDespawnPowerup (spewed only),
  Item.MaybeDespawnPowerup (spewed only), NGPAlterItemSpawns (New Game+ only), CTF (match mode CTF only), Robot carried drops
  (no MP gate).
- KeyTrace (Phase9KeyTrace.cs): [KEY] census 3 s after level start (netId, activeSelf/inHierarchy, pos, segment, nearest 4 doors
  within 45u: SECRET/open), 10-s diff (APPEARED / changed / GONE), Item.OnDestroy of keys with stack, Item.OnTriggerEnter of keys
  (who, server, throttled 2 s), Player.AddKey postfix, secret DoorAnimating.OpenDoor (first per door). Next run on sp_outer_01
  decides the fix; remove or reduce KeyTrace afterwards.

## 0.5.7 status (2026-10-04 17:40) - installed, UNTESTED
- Installed SHA1 f017d824448178e791d41dfa8a58801df631d90b (218112 bytes), verified in game folder + build-online. Protocol 17. Tag v0.5.7. 196 patches, 0 problems.
  Friend zip dist/olcoop-0.5.7-online.zip (SHA1 6606e666d0ab713709e7587eb0a8a2b9e08b145d).
- 0.5.6 runs 16:59 / 17:14 (host log only; user: "not hosting the key is there, hosting it disappears"; also an audio log missing;
  joiner could not break a button). Level was sp_outer_02 = TARVOS OUTPOST (Unity analytics line), continued from a save
  (CreateNewGame saved=True), not Ymir. The 15:07 Ymir run was a new game and its first key worked.
- Cause (IL + [KEY] log): SaveLoad.CompleteGameLoad -> DeserializeObjectsTransient<Item> SetActive(false)+Destroy on every scene Item,
  then SaveLoad.CreateNew (Instantiate of ItemTypeToPrefab, netId 0) per saved item. Item.Start -> UpdateDynamicManager.AddItem ->
  olmod GameMod.UpdateDynamicManager_AddItem prefix: IsMultiplayerActive && netId == 0 -> Destroy(c_go). Log 17:16:08.842: scene keys
  (netId 84/114, by DeserializeObjectsTransient) and the restored keys (netId 0, negative instance ids) destroyed after StartLevel.
  KeyTrace OnDestroy stacks are useless (Destroy is deferred to the end of the frame).
- SV1 (Phase9KeyTrace.cs): UpdateDynamicManager.AddItem prefix, Priority.First (before olmod's): host, co-op, NetworkServer.active,
  netId 0, has NetworkIdentity -> NetworkSpawnItem.Spawn(go) (NetworkServer.Spawn with the prefab assetId; joiners have
  NetworkSpawnItemHandler from NetworkSpawnItem.RegisterSpawnHandlers at game init). [ITEM] log. Unverified: whether a restored
  super item keeps its super state on joiners (spawn handler instantiates the plain prefab), and pickup sync of these items.
- Open: joiner could not break a button (17:01 run, host log shows no joiner hit at all; host's own hit at 17:03:23 worked). Need the
  joiner's log. Possibly save-related too (host level from a save, joiner's from the scene) - check the joiner's [WORLD] lines.

## 0.5.8 status (2026-10-04 17:50) - installed, UNTESTED
- Installed SHA1 7a85ecdc12654a50188c8c281a8093511ee55685 (223232 bytes), verified in game folder + build-online. Protocol 17. Tag v0.5.8. 199 patches, 0 problems.
  Friend zip dist/olcoop-0.5.8-online.zip (SHA1 0323addb5216743ae9ce73e039ae9e292ea6c917).
- 0.5.7 run 17:25 (host pid19988, saved=True sp_outer_02) / 17:26 (joiner pid11832, scene load): keys still missing. 0.5.7's
  diagnosis was WRONG: no [ITEM] line, SV1 never ran; the destroyed restored keys had activeSelf=False (destroyed before Start).
  Order of the Destroy batch (OnDestroy at end of frame): CTF flag objects (entity_item_cloak(Clone), m_type 25, pos 0, olmod
  CTFRegisterSpawnHandlers - DontDestroyOnLoad, not in item_prefabs), scene keys netId 5/35, then the restored keys at the key
  positions. Host census at +3 s: 0 keys. Joiner: scene keys exist locally but never spawned (netId 0, inactive) - host destroyed them.
  Remover of the restored keys still unidentified (single CompleteGameLoad call in StartLevel; not mod code: grep for Destroy/SetActive).
- Fix independent of the remover (Phase10SaveItems.cs): SR1 CompleteGameLoad prefix copies m_game_root["Items"] (private static, nulled at
  the end of CompleteGameLoad; entry = {"Item":{type,index,secret,amount,super,...},"gameObject":{"transform":{localPosition,
  localRotation}}}). SR2: 1.5 s after gameplay PLAYING, for each saved item without a live Item of that type within 1.5 u ->
  Instantiate(SaveLoad.GetPrefabFromItemType(type)) at the saved pose, copy index/secret/super/amount, NetworkSpawnItem.Spawn.
  SR3: Object.Destroy(Object) prefix (TargetMethods, 10 s window from the load) logs the stack for KEY_SECURITY / LOG_ENTRY items.
- Next run: read [ITEM] "save lists ..." (are keys/LOG_ENTRY in the save?), "restored missing saved ...", "Destroy(...) by:" (root
  cause), and [KEY] GONE/DESTROYED after the restore (would mean the remover also acts later). Joiner [KEY] APPEARED lines.

## 0.5.9 status (2026-10-04 18:05) - installed, UNTESTED (includes untested 0.5.8)
- Installed SHA1 c2b5b58b061f497456dfbb886eef8116a2e070f3 (224768 bytes), verified in game folder + build-online. Protocol 17. Tag v0.5.9. 200 patches, 0 problems.
  Friend zip dist/olcoop-0.5.9-online.zip (SHA1 cec1c3659e926dc53d23690ab4e7e44ad08bb8d5).
- 17:33 host (pid27288) / 17:38 joiner (pid19588) logs were STILL 0.5.7 (games started before the 0.5.8 install). Fresh new game
  sp_outer_01 then sp_outer_02. User: host sees keys + audio logs; joiner doesn't see them but can pick them up; also some power-ups;
  joiner could break the button on the fresh level (the unbreakable button was on the saved game).
- Log: host keys netId 16/21 activeSelf=False at the +3 s census, switched on at 17:35:05 / 17:39:25 (player nearby), picked up by the
  host (AddKey -> level 1, 2). Joiner keys stayed netId=0 inactive all level (never spawned). Audio logs: host picked 5, joiner played them.
- IL (UnityEngine.Networking, refs/UNET via tools/ildump.py): NetworkServer.SetClientReadyInternal spawns only objects with
  gameObject.activeSelf; nothing re-sends when an object is switched on later. NetworkIdentity.AddObserver -> NetworkConnection.AddToVisList
  -> NetworkServer.ShowForConnection (sends the spawn); RebuildObservers(true) adds every ready connection.
- IV1 (Phase10SaveItems.cs): host, every 0.5 s, Item.m_ItemList: activeSelf && netId != 0 && a ready joiner conn (id != 0) missing from
  identity.observers -> RebuildObservers(true). Items only. [ITEM] "sent ... to joiners". Unverified in game.
- Remaining: save-game button (joiner could not break it; on a fresh level it worked) - check after 0.5.8/0.5.9 on a save with both logs.

## 0.5.10 status (2026-10-04 18:15) - installed, UNTESTED (includes untested 0.5.8 + 0.5.9)
- Installed SHA1 af21132f2c0af43b57851c69a68ec1344d796fa1 (225280 bytes), verified in game folder + build-online. Protocol 17. Tag v0.5.10. 200 patches, 0 problems.
  Friend zip dist/olcoop-0.5.10-online.zip (SHA1 264baafebb88ad812022a3f4b294202e176a647a).
- User (17:55): INVITE THROUGH STEAM does nothing. Code: SteamLink.OpenInviteOverlay called SteamFriends.ActivateGameOverlayInviteDialog
  only, no log (17:33 host log has no line for it). The overlay is not attached when Overload runs under olmod.exe (HANDOFF 0.5.0 known
  limit) and is not visible in VR. Now: SteamUtils.IsOverlayEnabled() -> dialog; else Application.OpenURL("steam://open/friends")
  (Steam client friends list; Invite to Game uses rich presence connect=+connect_lobby <id>). Status line + [STEAM] log either way.
  Per-friend INVITE rows (InviteUserToLobby) are unchanged and need no overlay.

## 0.6.0-alpha status (2026-10-04 18:25) - installed, UNTESTED. First public release. New phase "alpha", build folder build-alpha
- Installed SHA1 215d6225b2bdd70b246c6bbf5ddadda3410539c0 (216576 bytes), verified in game folder + build-alpha. Protocol 17. Tag v0.6.0-alpha. 192 patches, 0 problems,
  0 compiler warnings. Player zip dist/olcoop-0.6.0-alpha.zip (SHA1 b338b1eb6fdac2fa63c6ca535d2658878ed467dc) from ./package.sh.
- 0.5.10 run 17:59-18:13 (host pid11840 + joiner pid11972 + both unity.log, all 0.5.10): user "looks real good". Saved game (sp_outer_02):
  SR captured 72 items, all 72 re-created and network-spawned (2 keys, 6 audio logs); Destroy trace confirmed the remover:
  GameMod.UpdateDynamicManager_AddItem.Prefix destroyed the restored netId-0 items (so 0.5.7's SV1 idea was right but its prefix
  never ran - unexplained; superseded by the restore). Joiner hit the button through the host on a save (18:05:59). Invite button:
  overlay enabled=False -> steam://open/friends. Errors: only olmod MPTweaksOnLoadoutDataMessage KeyNotFound (host, per join) and
  olmod ship smoothing NRE (joiner, once, suppressed). Unity logs: no exceptions.
- Cleanup (no gameplay change; patch-target diff vs 0.5.10 = exactly the removed diagnostics): removed KeyTrace (KT1-KT5), SV1, SR3
  Object.Destroy trace; SR1/SR2/IV1 -> Items.cs CoopItems (IT1 CompleteGameLoad prefix, IT2 one GameplayManager.Update postfix doing
  restore + visibility); warnings fixed (Steam Callback fields kept - GC - with #pragma 414); version/phase labels stripped from
  summaries; Objectives.cs single namespace.
- File renames (history above uses the old names): Phase0Instrumentation=Diagnostics, Phase1Session=Session, Phase1Fixes=NetcodeFixes,
  Phase2Robots=Robots, Phase2bWorld=WorldSync, Phase2bFlow=LevelFlow, Phase3Death=Death, Phase3Hud=Hud, Phase4Combat=Combat,
  Phase5PostLevel=PostLevel, Phase6Lights=ShipState, Phase7Menus=CoopScreen, Phase7Steam=SteamTransport, Phase8Objectives=Objectives,
  Phase10SaveItems=Items, CoopMenu=OptionsWindow, CoopOptionsMenu=OptionsScreen. Phase9KeyTrace deleted.
- Repo: installer sources moved dist/ -> installer/ (git mv); dist/ ignored, old committed zips untracked; package.sh; LICENSE (MIT,
  Blowntobytes); lib/README.md (Harmony 2.2.2, MIT); .gitignore also ignores publish/ and *.bundle.
- Release flow from now on: ./build.sh, VerifyPatches, ./package.sh, copy DLL + installer files to the phase build folder, install,
  SHA1 check, commit + tag, bundle. GitHub Release: the user creates it on github.com from the pushed tag and attaches the zip.

## 0.6.1-alpha status (2026-10-04 23:30) - installed, UNTESTED. Protocol 18 (LoadoutMsg 170 grew; new msg 195)
- Installed SHA1 7447093701460894f5b86bfd5f6f72cd816cd4d6 (223744 bytes), verified in game folder + build-alpha (olcoop-vr.bat also in
  both). Tag v0.6.1-alpha. 200 patches, 0 problems, 0 warnings. Player zip dist/olcoop-0.6.1-alpha.zip (SHA1
  aba5a1634e67e6ccbbc2a3d14569607c32e56bcd); release notes dist/RELEASE-NOTES-0.6.1-alpha.md.
- Runs analysed (all 0.6.0-alpha): 19:20/19:34 joiner logs (user BlownToBits = JOINER, host JosheM steam ...011202 in Wisconsin; host
  log not supplied - asked for it), 21:03 PeetzaGuest host + 21:04 user joiner (both logs, sp_titan_06 from a save), 21:36 user host
  (+ unity.log). README/known issue "Pickups don't always show up for everyone" not re-investigated (needs a host log).
- Map freeze (19:34:22 joiner opened the map, 19:34:26 host took the Ymir key -> [DUMP]/[RSYNC] (GameplayManager.Update postfix)
  stop, network-driven lines continue): Automap.Update EXIT does SetActive(false) on m_automap_objects ("_automap" children of
  Key-tagged objects = security keys AND audio logs, cryotubes, PropGeneric incl. switch_onetime - tags confirmed in level22 data)
  and GetComponentInChildren on m_doors; a network-destroyed one throws every frame -> EXIT never returns true. F18 (LevelFlow.cs)
  prunes destroyed entries in EXIT. unity.log of that session was overwritten, so the exception text itself wasn't seen.
- Host pickup FX: Item.OnTriggerEnter (server) -> CallRpcPlayItemPickupFX; RpcPlayItemPickupFX skips isLocalPlayer (stock MP: the
  picker played it in TryFakePickup on its client). IT3a tracks the item, IT3 (CallRpcPlayItemPickupFX postfix) invokes the item's
  PlayItemPickupFX for the host's own ship.
- Joiner ammo/energy: joiner = olmod sniper client (ignores RpcSetEnergy/RpcSetAmmo); server sends msg 135 PlayerAddResource only if
  MPTweaks.ClientHasTweak(conn,"sniper"); capabilities (msg 119) are sent in NetworkMatch.OnAcceptedToLobby (never in co-op), so
  ClientInfos[conn] was empty (unity.log 21:37 "MPTweaks: conn 20 OnLoadoutDataMessage clientInfo is now " - empty). IT4 patches
  ClientHasTweak: "sniper" = true for CoopHost.Verified conns on a co-op host (table is also cleared by MPTweaks.InitMatch). This also
  turns on 135 for AddEnergyDefault (energy centers), AddWeakEnergy, HUD messages client-side, weapon-sync 134 relays. IT5 disables
  olmod's MPSniperPacketsAddMissileAmmo.Prefix in co-op so missiles stay on our msg 174 (D2) only. olmod client range checks: energy
  <= 20, ammo <= 200 (co-op ammo box = 50 because IsMultiplayerActive; super ammo 1000 would be rejected), missiles <= 80.
- Upgrade points (SyncVars m_upgrade_points1/2, set in Player.AddUpgradePoint which also shows HUD + sound where it runs = host):
  IT6 prefix on the host: pickup of UPGRADE_L1/L2 (CoopPickups.Current) gives every other player AddUpgradePoint too; for joiner
  copies only the SyncVar is raised + msg 195 UpgradePointMsg {super, shared, total} -> joiner shows the stock message (+ "(TEAMMATE)").
  Host's own ship keeps the stock path.
- Carry-over: LoadoutMsg 170 now has slevel (Player.m_upgrade_level[10], ship upgrades) and points1/points2. Merge: slevel = max,
  points = carried (local fields); host Apply sets m_upgrade_level and the points SyncVars (the host copy is what syncs back). Before,
  each level's new Player started with 0 points for joiners and lost bought ship upgrades 0-3 (unlock flags 4-9 were already carried).
- Friendly fire: FF1 prefix now takes ref DamageInfo: teammate damage x0.5 when FF on (TeammateDamageScale), none when off.
- Hologuide: FindNextGuidebotObjective -> FindSegmentContainingKey searches RobotManager.m_master_item_list = FindObjectsOfType<Item>
  at level init + spewed items only (Item.Start). Joiner items arrive later (network spawn / IV1), host save-restored items are new
  instances. IT7 (Item.Start postfix) adds unlisted items in co-op; IT8 (Item.OnDestroy prefix) removes them (FindPowerupNearPlayer has
  no null check). Joiner key: ApplyKeys (msg 180) sets Robot.m_player_picked_up_security_key (stock sets it only in the server pickup).
- VR launcher: installer/olcoop-vr.bat (olcoop.bat + -vrmode openvr), "olcoop VR.lnk" from install.bat, removed by uninstall.bat,
  in package.sh. Not run on Windows yet.
- Robot lag (CA-WI): puppets render HostNow()-0.1 s (Robots.cs Tick, 20 Hz StateBatch) + one-way latency. Options proposed to the
  user (adaptive delay, dead reckoning to host time, RTT logging first); nothing changed.
- Wishlist from the user (not started): lobby member list on the CO-OP screen, 4 players, map/world ping visible through walls for
  15 s to everyone, weapons available to every player (per-player weapon pickups).

## 0.6.2-alpha status (2026-10-05 08:30) - installed, UNTESTED. Protocol 19 (new msgs 196 roster, 197 ping)
- Installed SHA1 daf3a050f91140daf67abae46abaadddb367157c (233472 bytes), verified in game folder + build-alpha. Tag v0.6.2-alpha.
  206 patches, 0 problems, 0 warnings. Zip dist/olcoop-0.6.2-alpha.zip (SHA1 1e0cc80153a55b042c6b4f04753830defe85f374).
- 0.6.1 run 06:58-07:17 (host BlownToBits pid12164 + joiner PeetzaGuest pid19068, both 0.6.1, saved sp_outer_02): user confirms
  host pickup sounds. Host hp=200 at OnStartLocalPlayer (save), refills later stopped at exactly 120 (07:14:07, 07:17:12).
  Cause: static Player.MAX_HITPOINTS/MAX_ENERGY set in every Player.Awake (200 SP / 120 IsMultiplayerActive); host's Player is from
  the main menu, joiner Players flip it to 120. User chose multiplayer rules: CoopCaps (Items.cs IT9/IT9b/IT9c): 120 on co-op
  Player.Awake, OnStartLocalPlayer, after SaveLoad.CompleteGameLoad; clamps armor (server) and energy (owner); Merge clamps energy.
  Reactor "maybe doubled" sound: not reproduced in logs (no per-sound logging); nothing changed, on the test list.
- Lobby.cs: msg 197 PingMsg {reply, t} on unreliable channel 2, 2/s both ways (host -> verified conns, joiner -> host), EWMA 0.2;
  CoopLobby.MyRtt (joiner). Msg 196 RosterMsg (host -> verified, 1/s): {pilot, steam, RosterState, ping ms, host}. States from
  CoopHost.Verified, m_Players (dead flag), HostReady.On/IsReady (new accessor), host GameManager state. CO-OP screen section
  "IN THIS SESSION (n/4)" (friend rows now stop above BACK), F8 window section (IMGUI: not visible in VR). [LOBBY] log on change.
  Tick: Overload.NetworkManager.Update postfix (runs in menus and levels).
- Robots.cs joiner display (default "predict"): render = HostNow() + Lead(), Lead = clamp(MyRtt, 0, RobotLeadMax=0.15);
  target = p1 + v1 * clamp(render - t1, 0, 0.35); on a new state Puppet.err = shown - target (snap > 4 u), decays with tau 0.1 s;
  rotation the same via Puppet.rerr. Old display in TickInterp (-cooprobots interp). [RSYNC] "joiner robots: predict ..." every 15 s
  with average correction (u) and snaps - use it to tune RobotLeadMax. Not changed: robot projectiles still start at the host's
  muzzle position (now slightly behind the drawn robot); host-side lag compensation for joiner shots (rewind) not done.
- F8 window Broadcast sent ConfigMsg without ff (friendly fire switched off on joiners when the mode was changed there): fixed.


## 0.6.3-alpha status (2026-10-05 17:00) - installed, UNTESTED. Protocol 20 (new msgs 198 item touch J->H, 199 reject H->J)
- Installed SHA1 3d2910665b1be4d05a9d62b7ab24ac842e8912e1 (239616 bytes), verified in game folder + build-alpha. Tag v0.6.3-alpha.
  213 patches, 0 problems, 0 warnings. Zip dist/olcoop-0.6.3-alpha.zip (SHA1 2ac3bcf487203e6193f63b1b1a2e1ddf0a6a9485).
- 0.6.2 run 15:51-16:01 (host BlownToBits pid16556, joiner PeetzaGuest pid21632, LAN rtt 8-23 ms, saved sp_titan_06, 93 items
  re-created): user confirms hologuide, starting armor/energy, session list. Joiner ammo 200 -> 250 (0.6.1 sniper fix works).
  No destroyable hit at all in either log (no button attempt captured).
- Map (F19, LevelFlow.cs): PlayerShip.FixedUpdateReadControls prefix while GameplayState.AUTOMAP in co-op: ClearCachedInput,
  UpdateCachedButtons, ClearCachedButtons, joiner still SendPlayerControlsToServer (empty). Same as the stock non-GAMEPLAY branch.
- Joiner pickups (Items.cs CoopTouch): Item.OnTriggerEnter on a client = TryFakePickup -> HideItem (SetActive(false), never undone)
  + FX; the real pickup needed the host-side joiner ship in the trigger. IT10 (TryFakePickup postfix, joiner, m_fake_picked_up)
  sends 198 {item netId}. Host OnTouch: item via NetworkServer.FindLocalObject, joiner Player by conn, alive, distance <= 12 u,
  then invokes the item's own OnTriggerEnter with the joiner ship's c_mesh_collider (stock checks incl. ItemIsReachable). Not
  picked up (full / unreachable / too far / no ship) -> 199 -> joiner sets m_fake_picked_up=false + SetActive(true). Double pickups:
  IT3 marks an item consumed (instance id) when CallRpcPlayItemPickupFX fires; IT3a prefix skips OnTriggerEnter for consumed
  items (also covers same-frame double triggers). Reset on GameplayManager.StartLevel. Why the host-side trigger misses was not
  proven (no per-touch logs before this build); the new [ITEM] touch lines show distance on the host for every joiner touch.
- Joiner buttons (W8, WorldSync.cs): Projectile.ProcessCollision applies damage only if NetworkManager.IsServer(); the always-on
  path (Projectile.OnTriggerEnter -> Destroyable.ApplyDamage) is skipped for upgraded player shots (m_upgrade >= LEVEL_1). W8
  prefix on the joiner: own shot + Destroyable in the collider's parents -> CoopWorld.SendHit (msg 179, existing host path).
  The host's copy of the same shot can also hit: a destroyable may take two hits for one shot (buttons only need one or two).
- Weapons shared (CoopPickups.ShareWeapon from IT3): WEAPON_* pickup -> UnlockWeapon(wt, false, true) on every other player still
  LOCKED (stock gives starter ammo 200 / energy 10 with an unlock). Missiles/armor/energy/ammo not shared (user).
- Esc menu (PM3, CoopScreen.cs): DrawPauseMenu postfix draws the roster at UI_LEFT + 40, y from -124 (two lines per player).

## 0.6.4-alpha status (2026-10-05 17:45) - installed, UNTESTED (includes untested 0.6.3). Protocol 21 (new msg 200 ship stats)
- Installed SHA1 2e8051b8fec703d19bbc53963c4e7c2f0f5eae1c (245760 bytes), verified in game folder + build-alpha. Tag v0.6.4-alpha.
  218 patches, 0 problems, 0 warnings. Zip dist/olcoop-0.6.4-alpha.zip (SHA1 798466882fc1fa46591d5872030923be226bce13).
- User (16:33): "clearly shot at a button" in the 15:53 run. Both logs have no Destroyable.ApplyDamage at all (W2 logs every call on
  the host via HostNoteHit, first 30), so no shot reached a destroyable's damage code - not the joiner's and not the host's own. Not
  explained yet. Candidates (unproven): the shots hit a Forcefield/SimpleShield (layer 24 "Bounce"; SimpleShield.ApplyDamage, not
  logged) in front of the button; or the button's collider is a trigger and upgraded shots take the trigger branch that ignores
  destroyables (Projectile.OnTriggerEnter, m_upgrade >= LEVEL_1). W9 (ProcessCollision prefix) logs player shots that hit a
  Destroyable (hp, m_invulnerable, dying), Forcefield, SimpleShield or layer 24 (40 per level); W9b (OnTriggerEnter prefix) logs
  upgraded player shots passing a Destroyable through the trigger branch (20). Next run decides.
- Spectate (Death.cs): HideShip(s, hide, keepCockpit) skips renderers under PlayerShip.c_cockpit (active on remote ships, see
  Player.RestorePlayerShipDataAfterRespawn else-branch); followed ship's c_cockpit forced active and restored; rig follows
  m_camera_parent (eye) instead of c_transform. Spectate.Target exposed.
- SpectateHud (Hud.cs): overlay slot 2 (stock uses 0/1), UIElementType 124, y 205/235/265 from centre: name, ARMOR/ENERGY/AMMO,
  weapon + missile xN. Host sends msg 200 StatsMsg {netId, hp, energy, ammo, weapon, missile, missile ammo} 4/s on channel 2 to
  verified joiners while a level runs (>= 2 players); joiner uses entries < 2 s old, else its own copy. Joiner copies of the host's
  energy/ammo are stale otherwise (olmod MPSniperPacketsDisableRpcSetEnergy/Ammo: client side always skipped).

## 0.6.5-alpha status (2026-10-05 19:00) - installed, UNTESTED. Protocol 22 (new msg 201 ping)
- Installed SHA1 b708bb60b2020c03a6b37d8bb86a2662f584f134 (257024 bytes), verified in game folder + build-alpha (+ olcoop-steamvr.bat,
  olcoop-oculus.bat in both). Tag v0.6.5-alpha. 232 patches, 0 problems, 0 warnings. Zip dist/olcoop-0.6.5-alpha.zip (SHA1
  5bff19728044bc8474e83651668c550a217e91eb). The old olcoop-vr.bat is still in the user's game folder until install.bat runs.
- 0.6.4 run 16:42-16:52 (host PeetzaGuest pid22284, joiner BlownToBits pid8312, LAN, saved sp_titan_06): 16 joiner touches, all
  picked up on the host at ~2.2 u (host log printed type NONE: read after the pickup; fixed). F19 logged. Spectate start/readout
  logged. No W9/W9b lines (no shot hit a destroyable/shield in either game).
- Spectate HUD: Viewer.c_ui_mesh_transform (child "_ui_mesh" of the ship's c_cam_controller) moved under the spectate rig on Start and
  back on Stop; HUD element re-created (the death sequence DestroyType(HUD) at m_dead_timer <= 0). HUD9: UIElement.DrawHUD
  prefix/finalizer swaps GameManager.m_player_ship / m_local_player to the followed ship for that call only. Joiner applies msg 200
  stats to its copies of OTHER players (hp, energy, ammo, weapon, missile + ammo). Overlay now only "SPECTATING <name>" (y -250).
- Claws: RobotManager.Update wakes sleeping/lurking robots within 15 u of GameManager.m_player_ship 0.25 s after
  m_local_player.m_player_projectile_fired, which ProjectileManager.FireProjectile sets for EVERY PLAYER projectile (host copies of
  joiner shots too). P19 (FireProjectile prefix/postfix, host): joiner-owned shot -> restore the host's flag/timestamp, queue
  CoopAwaken for that joiner's position; P20 (RobotManager.Update postfix) calls MaybeAwakenRobots(joiner pos) after 0.25 s.
  CoopTargets.Choose visibility now = Robot.VisibilityRaycast (mask 67256832, first hit = ship root on layer 9) instead of the
  LOS_MASK linecast. Not changed: many robot decisions read the host's m_local_player.m_cloaked / m_player_ship.m_headlights_on.
  Robot activation itself was fine (UpdateActiveStatusRobotsOnly(force) runs every frame, P11 counts joiners).
- Relevance: RobotManager.UpdateActiveStatusAll (items, doors, triggers, props) only runs when UpdateChunkActivationDueToPlayerMovement
  (host segment change); Item/Door/PropInRelevantSegment use the host segment only. P15 makes the movement check true when any
  joiner changed segment (CoopRelevance, once per change); P16-P18 postfixes count segments visible from any living joiner.
  Expected to fix README "pickups don't always show up" and joiner-only buttons far from the host (props off on the host). Untested.
- Ping.cs: MapCamera.SetMarker postfix (stock FIRE_FLARE in the map; AutomapMarker.MarkerPosition after its wall snap) -> msg 201
  {pos, name}; joiner -> host -> other joiners; host -> joiners. Markers: primitive spheres, material Hidden/Internal-Colored with
  _ZTest Always (through walls), queue 4000; world copy layer 0 scaled by camera distance, map copy on MapCamera.m_map_focus's
  layer; 15 s; one per player name. Map centre sphere = child of MapCamera.m_map_focus while GameplayState.AUTOMAP.
  Hologuide: PlayerShip.GuidebotCommandStrings[3] (CRYOTUBE) shows PING for 60 s after a ping; IssueGuidebotCommandFromWheel prefix
  with m_guidebot_command 3 sets the lead flag; Robot.FindSegmentContainingCryotube prefix returns the ping segment
  (CreatePathToSegment) and sets Robot.m_guidebot_special_goal_segment; within 8 u -> Robot.m_player_reached_cryotube = true.
- Installer: olcoop-vr.bat renamed olcoop-steamvr.bat; new olcoop-oculus.bat (-vrmode oculus); shortcuts "olcoop SteamVR" /
  "olcoop Oculus" (install removes "olcoop VR.lnk" and the old bat).

## 0.6.6-alpha status (2026-10-05 19:30) - installed, UNTESTED. Protocol 22 (no wire change)
- Installed SHA1 a9c712dddd8d2d76c7c9875bd312f26d256d2412 (257536 bytes), verified in game folder + build-alpha. Tag v0.6.6-alpha.
  232 patches, 0 problems, 0 warnings. Zip dist/olcoop-0.6.6-alpha.zip (SHA1 f3135f15548437cafe94d1f1a90837fe80b971dd).
- User (17:31): sphere 75% smaller, teal, through all geometry from anywhere. Ping.cs: material colour (0, 0.8, 0.75, 0.9); focus
  sphere 1.2 -> 0.3, map ping 2.5 -> 0.625, world ping max(0.6, d*0.025) -> max(0.15, d*0.00625); MeshRenderer
  allowOcclusionWhenDynamic = false (Unity occlusion culling skipped it behind walls before _ZTest Always applied - likely, not
  confirmed); beyond 0.9 x Camera.farClipPlane the world marker is placed on the same line of sight at that distance, scaled to keep
  its apparent size.

## 0.6.7-alpha status (2026-10-05 20:00) - installed, UNTESTED. Protocol 22 (no wire change)
- Installed SHA1 416f99b15f66949c9f90fc8e5ae4cd4718530806 (257536 bytes), verified in game folder + build-alpha. Tag v0.6.7-alpha.
  233 patches, 0 problems, 0 warnings. Zip dist/olcoop-0.6.7-alpha.zip (SHA1 e422259f77659ed60cb144df5f06a5805e12cbdc).
- User (17:47): markers 25% larger; drop the CRYOTUBE -> PING wheel label ("not consistent enough"); guide out + active ping -> go
  there unless commanded from the wheel; map text "USE FLARE TO PING".
- Ping.cs: sizes 0.375 / 0.78 / max(0.19, d*0.0078). Wheel label code removed. Show() -> OnNewPing (s_pending); GuideTick: pending and
  ping < 15 s old and Robot.m_guidebot != null && Robot.GuidebotAlive -> Robot.m_guidebot_goal = GO_TO_CRYOTUBE (stock
  GuidebotSetGoal -> FindSegmentContainingCryotube, PG4 returns the ping segment while s_guiding). PG3 is now a postfix:
  IssueGuidebotCommandFromWheel returned true -> CancelGuide. PG8: UIElement.DrawMapHUD postfix draws the hint at
  (0, UI_BOTTOM - 32), teal.

## 0.6.8-alpha status (2026-10-05 20:45) - installed, UNTESTED. Protocol 23 (new msgs 202 own flare color J->H, 203 table H->J)
- Installed SHA1 7169d434534dfedfbfbc9bf192f048c2542d2a1c (264704 bytes), verified in game folder + build-alpha. Tag v0.6.8-alpha.
  239 patches, 0 problems, 0 warnings. Zip dist/olcoop-0.6.8-alpha.zip (SHA1 2e12878398b678bda08b065ac6d079b44d2e3138).
- User (18:01): 0.6.7 "looks good"; pings 30 s; per-player flare colors (6 choices), as bright as the original.
- Flare prefab read from Overload_Data/resources.assets with UnityPy (tools: /tmp script, not committed): proj_flare = Light
  (0.353, 0.647, 1; intensity set every frame in Projectile.UpdateDynamic), child _fill_light Light (0.551, 0.703, 1, 0.4, range 20),
  _glow/_glow2/_glow3 ParticleSystems, _lens_flare ProFlare (GlobalTintColor). Materials live in sharedassets0.assets (not read).
- FlareColors.cs: CoopSettings.FlareColor (own setting, flarecolor= in olcoop-settings.txt; CO-OP OPTIONS item ID_FLARE, cycles,
  never read-only). Projectile.Fire postfix (flare types, co-op): owner ship -> color (local setting, else table by netId) -> Apply:
  originals remembered per projectile instance (pooled) and restored for ORIGINAL; lights' color = tint; fill intensity x Boost;
  particle startColor = tint x max(original rgb) (alpha kept) + already-emitted particles recolored; ProFlare.GlobalTintColor = tint.
  UpdateDynamic postfix: main light intensity x Boost. Boost = clamp(lum(original light)/lum(tint), 1, 2): RED 1.66, PURPLE 1.24,
  others 1. Table: joiner sends 202 every 2 s in a level; host sends 203 (all players incl. its own) every 2 s.
  build.sh now references UnityEngine.ParticleSystemModule.
- Ping.cs Lifetime 15 -> 30 s (markers and the hologuide start window).

## 0.6.9-alpha status (2026-10-05 21:45) - installed, UNTESTED. Protocol 24 (msg 200 grew; new 204 lockdown/boss bar H->J, 205 own HUD J->H; status 188 code 3)
- Installed SHA1 bc3a26fccf0c116602baa9663176e85941cc3772 (281600 bytes), verified in game folder + build-alpha. Tag v0.6.9-alpha.
  254 patches, 0 problems, 0 warnings. Zip dist/olcoop-0.6.9-alpha.zip (SHA1 5ee875834dc8e991adbaa8229782c485250bf2ed).
- 0.6.8 runs 19:29-20:45 PT, 4 players over Steam, host DescMax7930 (host clock = PT + 2 h; match by Steam lobby id), joiners
  BlownToBits (pid26932 20:12, pid28112 19:29 from the PC), JosheM (no log), PeetzaGuest (pid20216). Levels outer_01-05, titan_06.
  All [INIT] 0.6.8-alpha protocol 23.
- Lockdown: joiners logged "script N ScriptLockdownMaster is host-only; not run here" -> no LockdownBegin on joiners (counter
  UIElement ~7272 reads LockdownActive/LockdownRobotsRemaining; alarm cues 361/351; WarningPopup), and LockdownDoors never
  ForceClose'd there. Host copy of a joiner's ship is authoritative -> invisible wall at the host's closed door.
  Lockdown.cs: ScriptLockdownMaster removed from HostOnly (and both lockdown scripts kept out of the catch-up history: NoHistory);
  joiner guards LK1 LockdownSpawnBot, LK2 LockdownUpdate (private), LK3 LockdownDestroyedBot -> skipped while CoopWorld.Matched.
  Host msg 204 LevelHudMsg {active, boss, showHP, clear, remaining, hpPct, name, script id} on change (<=10/s) + 1/s. Joiner: runs the
  script by id if the host is in a lockdown we haven't started (late join), sets the count (bot-died cue on a drop), LockdownEnd(clear)
  when the host's ends (LK7 records the host's clear flag). Boss lockdowns untouched (each machine's boss copies count down and start
  the escape; Goliath = BOSS1 + BOSS1B). [LOCK] log lines.
- Boss/reactor bar: ReactorShowHP/ReactorHPPct/ReactorName are set by Robot damage (host) and each machine's Reactor.Update from its own
  copy. LK5 (DrawHUD prefix, Priority.First) applies the host's values from msg 204 on joiners (< 3 s old).
- Lockdown teleport outside the room: HostScriptActivated is a W1 postfix, DoorAnimating.ForceClose only starts the close
  (OpenForever=false, m_open_timer=0), so the regroup linecast passed the open doorway. CoopHost.FindNear now restricts every spot
  (TryAround via SpawnOk, TrySegments already) to RoomOf(anchor): segments reachable without crossing a door portal (DoorData != null).
  Applies to lockdown regroups, joiner spawns and respawns. The logs show every lockdown regroup moved the others ("moved netId=..");
  "not teleported" was most likely the out-of-room spots - check [FLOW] "lockdown: moved" against what the players saw.
- Exit stuck (PeetzaGuest 19:59:53-20:01:01, gpState=EXIT, ship parked at (24, 2.7, 54) seg 1272): stock ExitSequenceFrame pushes the
  ship straight (AddForce) at m_path_to_exit[m_exit_path_index] centres, starting at index 0 = the ExitSegmentType.Start segment
  (CreatePlayerPathToEnd), and only EscapeLevels within 2 u of path[len-2]. Our 10-u "lane spot" below the exiting ship had a wall
  between it and the Start segment. LevelFlow.cs ExitTunnel: host builds one slot per player on the path polyline (Start ->
  path[len-2]), 5 u apart (min 2.5, compressed for short paths), trigger-er in front; HostPlaceSelfForExit(door) / Regroup / revive
  use the slots; X2 (ExitSequenceStart postfix, every machine) sets m_exit_path_index to the next path point ahead of the local ship
  and m_camera_path_index to match; X3 (ExitSequenceFrame postfix) forces the stock completion (m_exit_completing, timer 1.1) after 5 s
  without getting 1 u closer to the end or 25 s total. X1 (ship colliders ignore each other) unchanged. Teleport/warp exits keep the
  old placement (no flight). Log: [FLOW] "exit tunnel: n slot(s)", "placed in the exit tunnel", "exit flight starts at path point",
  "exit flight stuck ... finishing it".
- READY UP from the menus: the host's ready check counted a joiner who joined during the end-of-level screens (22:12:41 host) but that
  joiner never sent Ready (ReadyTick only after its own level end). HostReady.Remind (MenuManager.Update) sends status 3 every 3 s
  to verified joiners not ready; joiner PostLevel.HostWaiting (expires after 10 s), ReadyButton -> main menu CO-OP button reads
  "CO-OP: READY UP" (select = ready) and the CO-OP screen gets a READY UP item; ManualReady makes ReadyTick send Ready. Cleared when
  not connected / host stops waiting / level start. GameplayManager.LevelIsLoaded is NOT cleared on returning to the menus: use
  GameManager.m_game_state == MENU.
- Spectate lighting: ChunkManager.ActivateChunks / DisableLights / UpdateLights / DisableReflectionProbes / AmbientSoundsEnable all use
  GameManager.m_player_ship (segment visibility, lights within 60 u). SP1 (Death.cs SpectateView) swaps in the followed ship for those
  calls (its SegmentIndex computed from its position - remote copies keep 0 on joiners - and restored); Spectate.Next/Tick re-run
  ActivateChunks/DisableReflectionProbes/DisableLights when it changes segment; Stop restores. [SPECT] "level lights/chunks now follow".
- Spectate HUD: msg 200 now carries hp, energy, ammo, weapon, missile, missile ammo[8], weapon/missile levels[8], boost heat,
  overheat timer, boosting, 10/s. Joiners send their own values (205, unreliable, 10/s); the host uses them for joiner entries
  (armor from its own copy). HUD9 writes the followed player's newest values (< 1.5 s) into its Player/PlayerShip for the DrawHUD call
  only and restores them. [SPECT] "HUD drawn with netId=..'s live values".
- Main menu version label 20% of the UI height lower (OptionsScreen M5).
- Reviewed by a separate agent before release: fixed report staleness (shared Stats object), lockdown clear flag, exit indices reset by
  a late CreatePlayerPathToEnd (PathPoints keeps idx/cam during EXIT), READY UP state not cleared on leave.
- Still open: buttons a joiner couldn't break (W9/W9b: no hit lines in these logs either), robot lag at long distance, reactor sound
  maybe doubled, README pickups issue (P16), per-player pickups, 4 players (this run had 4: lobby/joins/levels worked per the logs).

## 0.6.10-alpha status (2026-10-06 05:45) - installed, UNTESTED. Protocol 25 (new msgs 206 upgrade offer H->J, 207 fabricator FX H->J, 208 cryotube H->J)
- Installed SHA1 8f203b318b9b6c460a5d95a45eab02089b7267f4 (289792 bytes), verified in game folder + build-alpha. Tag v0.6.10-alpha.
  260 patches, 0 problems, 0 warnings. Zip dist/olcoop-0.6.10-alpha.zip (SHA1 49434cf52ae391ad0c6e0c8c6bc36e4bf383100e).
- 0.6.9 run 04:43-05:05 PT: PeetzaGuest host (no host log), BlownToBits joiner pid23092 (0.6.9, protocol 24), levels titan_06,
  outer_05 (Goliath). Log: READY UP from the menus worked (04:54:55 pressed, ready sent); exit flights "start at path point 0/59" and
  "1/59"; spectate followed netId 443 with live HUD values and level lights following it. No exceptions in unity.log during spectate.
- Fabricators (RobotMatcen, "AUTO-OP FABRICATOR"): ScriptActivateMatcen is host-only, so joiners never ran ActivateMatcen (m_effects,
  m_active_light) and MatcenFrame (countdown spawn_mini_flash1 + matcen_trail1 + cues 356/355; SpawnRobot spawn_flash1) - MatcenFrame also
  spawns, so it stays host-only. WorldFx.cs: matcens indexed by position on every machine; host FX1 (MatcenFrame prefix/postfix) sends
  a countdown effect when m_next_mini_effect drops (num = m_spawn_timer * 4, sound if m_sound_ready was set) and a spawn when
  m_total_spawns grows; FX2 (ActivateMatcen postfix) + every 5 s resend of active ones; joiner skips MatcenFrame (FX1 prefix) and plays
  the effects. UpdateStatic (self-destruct, flare tint, DestroyMatcen when its destroyable dies) still runs on joiners. Note: stock
  MatcenFrame only counts down/spawns while m_player_ship (the HOST's ship) is within 50 u of the spawn point - unchanged.
- Shredder (EnemyType.BLADESA, m_is_melee): blades spin in the AI tick (Robot.cs: MaybeSpinBlades(AI_mode == CHARGE && AI_submode ==
  ATTACK)); puppets skip FixedUpdate (P5), so P5 now calls MaybeSpinBlades from the host-sent mode/submode. LateUpdate rotates the blades.
- Cryotubes: PropCryotube.OnTriggerEnter collects on each machine for its own copy of a ship (layer != 12). FX3 (Collect postfix, host)
  sends msg 208 index; joiner calls Collect() unless m_has_been_collected. [FX] log lines.
- READY UP before every level: HostReady.Gate (PlayGameUpdate prefix) now also arms a ready check when joiners are connected and no
  check was just released, ONLY in MenuSubState.INIT and not when returning from a secret level (PlayGameUpdate runs every frame of
  INIT/ACTIVE/START and INIT calls LoadLevel -> F16 HostReady.End; arming in ACTIVE would hang every level start - caught in review).
  Remind sends status 3 to all verified joiners every 3 s while waiting (ready ones too, so their button reads CO-OP: WAITING FOR HOST).
- Late joiner upgrades: HostReady.Begin (level done) snapshots the host's m_upgrade_points1/2; Remind also sends msg 206 {next scene
  (LevelIsLoaded ? GetNextLevel() : Level - AdvanceLevel runs when the results screen continues), points} to non-ready joiners.
  Joiner READY UP with a fresh offer (< 10 s, points > 0): CreateNewGame(story, idx), set the points, PostLevel.Begin(), UPGRADE_MENU
  -> stock CONTINUE (UpdateUpgrades, GoToNextBriefing) -> LEVEL_BRIEFING (READY UP) -> PLAY_GAME gate (loadout captured, ready sent).
  Offer cleared on status 2.
- Spectating like normal play: Spectate.NormalView (on follow, every tick, in HUD9): ShowCinematicBars(false) (StartDyingCamera turns
  them on; UpdateDyingCamera re-runs it because we keep DeathPaused false), ui_bg_dark = false, UIElement.HUD_ALPHA = 1 (only our own
  living ship's Update raises it). Followed cockpit shown only if IsCockpitVisible (our opt_cockpit / opt_cockpit_VR).
- Main menu version label: x + 40% of the UI width.
- Reviewed by a separate agent: fixed the INIT-only gate (above), stale offer after release.
- Host log of the 0.6.9 run (PeetzaGuest pid10572, 0.6.9-alpha, supplied 05:45) confirms: host cryosLevel 0 -> 4 / 3 -> 6 while the
  joiner's stayed 0 all run (joiner never ran Collect for the host's pickups); ScriptActivateMatcen ran host-only at 04:53:30,
  04:56:03, 04:58:30. Its 5 errors are the known olmod MPTweaksOnLoadoutDataMessage KeyNotFound at each joiner level load (0.4.13 note).

## 0.6.11-alpha status (2026-10-06 14:55) - installed, UNTESTED. Protocol 25 (no wire change)
- Installed SHA1 59d31f7cbdab66a38ff26ee7aaed0fdc6fee9232 (291328 bytes), verified in game folder + build-alpha. Tag v0.6.11-alpha.
  260 patches, 0 problems, 0 warnings. Zip dist/olcoop-0.6.11-alpha.zip (SHA1 963ae5d4c17722115a77f02e5f83c74e46a7734d).
- 0.6.10 run 14:28 (BlownToBits joiner pid5492, 0.6.10 protocol 25; host PeetzaGuest, no host log): joiner got msg 208 for cryotubes
  5,4,3,2 -> "not found" (FindObjectsOfType skips inactive objects; props outside the joiner's visible segments are SetActive(false));
  1 and 0 "already collected here". WorldFx OnCryo now uses Resources.FindObjectsOfTypeAll + InScene.
- Spectating (user: "literally no change"): log shows HUD9 ran with live values; NormalView ran each tick. UIManager.Draw itself (stock,
  ~7160): MP branch (co-op has IsMultiplayerActive) draws all elements, but DrawFullScreenEffects only if !m_player_ship.m_dying, and
  DrawFullScreenEffects draws the dying black-out quad from m_player_ship.m_dying/m_dead; DrawMultiplayerNames only without bars. HUD9
  now swaps ship/player + live values around the whole UIManager.Draw (not UIElement.DrawHUD), re-creates the HUD element if missing,
  and logs [SPECT] "ui: hudElement hudAlpha HUD_ALPHA bars bgDark bgFade blackOut vr elements uiMesh cam" every 5 s. NOT a confirmed
  diagnosis: if the next run is still wrong, read those lines (and ask the user for a screenshot / flat vs VR).

## 0.6.12-alpha status (2026-10-06 15:30) - installed, UNTESTED. Protocol 25 (no wire change)
- Installed SHA1 53e3eebf47243686781574926e26665217eabf67 (296448 bytes), verified in game folder + build-alpha. Tag v0.6.12-alpha.
  265 patches, 0 problems, 0 warnings. Zip dist/olcoop-0.6.12-alpha.zip (SHA1 04f88a2103494547b2885d337e9935eeafcf872a).
- 0.6.11 run 14:48 (host PeetzaGuest pid10244, joiner BlownToBits pid14608, both 0.6.11): [SPECT] ui: hudElement=True hudAlpha 1
  HUD_ALPHA 1 bars False bgDark False blackOut 1 vr False elements=1 -> the HUD element exists and is drawn at full alpha, still not
  seen. That line read the viewer AFTER the swap (followed ship's), so the UI surface location was not proven. The UI path: UIManager
  draws url[] layers -> GameManager.m_ui_camera render texture -> Viewer.c_ui_mesh_transform (curved mesh, radius 5.2, child of the
  camera controller) seen by Main Camera. Spectate.KeepHud (every tick, via NormalView) now keeps GameManager.m_viewer's UI surface on
  the spectate rig at zero and active, logging "UI surface was on '..'" when it had to fix it; LogUi runs before the swap and adds
  viewerOnMainCam, uiLayerSeen (camera culling mask), uiRenderer, camToUi distance, camNear. If still no HUD, those lines decide.
- No pause in co-op (user): GameplayManager.ChangeGameplayState -> PauseGameplay (timeScale 0, AI off) for any non-PLAYING state outside MP
  scenes. X4 skips PauseGameplay while others are in the session (MenuOpen flag). With the Esc menu open GameManager runs only
  MenuManager.Update (state MENU) and GameplayManager.Update's PLAYING case (game time, RobotManager.Update -> our robot sync, statics,
  explosions, lockdown, escape) stops: X8 (MenuManager.Update postfix) runs that world tick plus this assembly's parameterless
  GameplayManager.Update postfixes (NOT stock Update: its first line MENUS -> ChangeGameplayState(PLAYING) resumes the game - caught in
  review); X9 does the tick while the automap is open. MenuOpen cleared by UnPauseGameplay / DoneLevel / level load. Note (review): saving
  from the pause menu now serializes a running level.
- CO-OP screen: PLAY CAMPAIGN (host) -> MenuState.MISSION_SELECT (stock main menu item 0). Friend list paged (rows that fit above BACK,
  < PREV / NEXT > half items ids 8/9, PAGE x/y), no 7-friend cap.
- Challenge mode co-op requested by the user: NOT started. Needed: joiner C1 resolving challenge levels (GameManager.ChallengeMission
  instead of StoryMission), ChallengeManager waves host-only (joiners would spawn their own), challenge score/timer HUD sync, results/
  end flow (CHALLENGE_RESULTS) for joiners, CHALLENGE_SELECT button for the host. New phase -> new build folder when started.


## 0.6.13-alpha status (2026-10-06 15:40) - installed, UNTESTED. Protocol 25 (no wire change). 0.6.12 items still untested.
- Installed SHA1 39a83551c0508a9a19a5e10255a098a4fe92ea91 (296960 bytes), verified in game folder + build-alpha. Tag v0.6.13-alpha. 265 patches, 0 problems, 0 warnings.
  Zip dist/olcoop-0.6.13-alpha.zip (SHA1 cea776773a79bedd310180442b281441458fab5b).
- 0.6.12 run 15:10 (PeetzaGuest pid12792, BlownToBits pid19232, both 0.6.12): user "joiner could not click a name to join or get an
  invite; friend list very slow". Log: PeetzaGuest ROLE HOST 15:10:18, "lobby creation failed: k_EResultNoConnection" 15:10:28, then 11x
  "invite: no lobby yet" (his rows were INVITE buttons); BlownToBits hosted 15:11:10, invited PeetzaGuest 15:11:40 (True), nothing
  arrived. k_EResultNoConnection = that Steam client had no connection to Steam's servers (also explains slow persona/friend data). Not
  the 0.6.12 paging/campaign changes. Fix: OnLobbyCreated failure -> CoopConfig.ClearRole + explicit LastStatus; Invite without lobby
  sets LastStatus.

## 0.6.14-alpha status (2026-10-06) - installed, UNTESTED. Protocol 25 (no wire change). 0.6.12/0.6.13 items still untested.
- Installed SHA1 fdf147a8a45301f40508bdeb409f34dd14c404a2 (297984 bytes), verified in game folder + build-alpha. Tag v0.6.14-alpha. 265 patches, 0 problems, 0 warnings.
- Spectating HUD root cause (log `uiRenderer=False`): CoopDeath.HideShip(local wreck) disabled Viewer.c_ui_mesh_transform's MeshRenderer
  (_ui_mesh is under the ship's c_cam_controller). HideShip now skips it; Spectate.KeepHud re-enables it and logs "[SPECT] UI surface renderer was off".
- Respawn timer: HUD9 swaps GameManager.m_player_ship to the followed ship during UIManager.Draw (overlays drawn inside), so TimerWanted saw
  a live ship. SpectateHud.RealShip holds ours during the swap.
- Esc while spectating: Spectate.Tick opens PAUSE_MENU (stock DoPauseGameplay requires !m_dying); guarded so the Esc that closes the menu
  doesn't reopen it. HUD9/NormalView only run while gameplay state PLAYING. Log: "[SPECT] Esc while spectating".
- READY UP on join: HostReady.Remind arms a menu ("lobby") check when verified joiners exist and the host is in MENU state outside
  PLAY_GAME/PAUSE_MENU (back stack checked). Gate at INIT uses the marks. Main-menu drop only for after-level checks. Log: "[FLOW] host: N joiner(s) connected in the menus; offering READY UP".
- Pending: co-op challenge mode (new phase, new build folder) - awaiting go-ahead.

## 0.6.15-alpha status (2026-10-06) - installed, UNTESTED. Protocol 25.
- Installed SHA1 075d8077a85161e63547611d2ca5cb9ec088cf79 (297984 bytes), verified in game folder + build-alpha. Tag v0.6.15-alpha. 265 patches, 0 problems, 0 warnings.
- 15:54 run (0.6.14, joiner log only; host log not yet seen): team wipe -> CoopDeath.DoReset -> SwitchToMenu(PLAY_GAME) -> HostReady.Gate at
  INIT armed the initial ready check (added 0.6.10) -> joiners are still in the level dead (they don't self-leave since 0.3.10), never
  ready -> deadlock. Fix: DoReset calls HostReady.SkipGateForRestart (End + s_released; F16 LoadLevel clears it). Log: "[FLOW] host: level restart; no ready check".
- User thinks the 0.6.14 HUD/timer/Esc/READY UP fixes work; more testing pending.

## 0.6.16-alpha status (2026-10-06) - installed, UNTESTED. Protocol 26 (StateBatchMsg entries carry animator state).
- Installed SHA1 a3f98d13fff0317eaae8ea4694575ef62bbce4a8 (299520 bytes), verified in game folder + build-alpha. Tag v0.6.16-alpha. 265 patches, 0 problems, 0 warnings.
- 16:05 run (0.6.15): restart confirmed fixed. Host dumps show joiner ship seg=0 forever: PlayerShip.SegmentIndex is only copied from
  c_moving_object for GameManager.m_player_ship (RobotManager.cs:319, GameplayManager.cs:3489). Robot AI reads m_player_ship.SegmentIndex
  (AI_last_visible_player_segment, same-segment ATTACK). CoopTargets.Push now refreshes the target's SegmentIndex. Log "[RSYNC] host: robot target netId=... segment set to".
- RState + anim (layer-0 shortNameHash, int) + animT (byte). Host Capture reads Robot.c_anim (private, FieldInfo RobotJoinNet.f_anim);
  joiner ApplyAnim plays it when different (HasState check). Log "[RSYNC] puppet id=... animation set from the host". build.sh now references UnityEngine.AnimationModule.
- Not done: spectating HUD selected-weapon highlight (user OK to leave).

## 0.6.17-alpha status (2026-10-06) - installed, UNTESTED. Protocol 27 (RState + animSpeed byte).
- Installed SHA1 3ac53380d305f87947cb73394ebbd7cd07fc9e62 (299520 bytes), verified in game folder + build-alpha. Tag v0.6.17-alpha. 265 patches, 0 problems, 0 warnings.
- 16:26 run (0.6.16): joiner replayed state 'active' (hash 1260321794) for puppet id 4 every 50 ms: ApplyAnim compared with the puppet's
  current state, which doesn't change until the animator evaluates (sleeping robots: speed 0). Now Puppet.lastAnim (host-side changes
  only) + animator speed synced (animSpeed = speed*50).
- Segment fix confirmed in host log ("segment set to"). Claw hits on the joiner with the host far: 16:27:58 (~23 u), 16:28:20 (~57 u), 16:29:14.
- Known gap: an animator re-enabled after culling restarts at its default state; not replayed until the host's state changes.

## 0.6.18-alpha status (2026-10-06) - installed, UNTESTED. Protocol 27 (no wire change).
- Installed SHA1 eef6317da4eb8de1a49cd25e396c4a7204a22b7f (300032 bytes), verified in game folder + build-alpha. Tag v0.6.18-alpha. 265 patches, 0 problems, 0 warnings.
- 16:51 run (0.6.17): host animators culled out of the host's view (prefab cullingMode), so normalizedTime never advances; claw AI
  transitions wait on it (ClawSetAnimationState/ClawLegalToSwitchAnimState/MaybePlayQueuedAnimation). Joiner log: claw id 3 in 'waking'
  (hash -2143358888) 16:54:35 -> 16:57:17. HostAnimators.Keep (from P4 host branch) sets AnimatorCullingMode.AlwaysAnimate once per robot.
  Log "[RSYNC] host: CLAWBOTA animator was ...; now always animates". Watch host frame rate on big levels.

## 0.7.0-challenge status (2026-10-06) - NEW PHASE "challenge", installed, UNTESTED. Protocol 28 (msgs 209-212). Folder build-challenge.
- Installed SHA1 67eb227ac033619a732f4de6ed6c5ed068675d5a (314880 bytes), verified in game folder + build-challenge. Tag v0.7.0-challenge. 278 patches, 0 problems, 0 warnings.
- User decisions: deaths follow the co-op death setting (Respawn/Spectate: run ends when nobody alive; Hardcore: first death ends it);
  each player picks own loadout on the briefing; kill upgrades for everyone.
- src/olcoop/Challenge.cs: 209 ChallengeInfo (level idx in ChallengeMission, countdown, difficulty; host on CHALLENGE_BRIEFING every 3 s
  + before every scene send), 210 state 4/s (score, kills, time, combo, end reason), 211 kill upgrade (joiner runs UpgradeRandom* on its
  own player and re-sends its loadout), 212 run over (everyone opens CHALLENGE_RESULTS via PlayerHasDied with AllowResults bypass of D2).
  Joiner skips ChallengeManager.Update (JoinerUpdate: countdown + beeps + combo decay), AddKill blocked, ChooseSpawnPointSinglePlayer -> null.
  Host: countdown expiry ends the run (HostUpdatePrefix; first expiry with host alive = stock COUNTDOWN COMPLETE, then end; deferred to CH9
  postfix), SpawnRobot swaps GameManager.m_player_ship to a random living player (segment index refreshed), joiner start armor
  InitChallengeForPlayer + cap clamp (CH10), leaderboard upload skipped in co-op (CH13). Death.DoReset in challenge -> HostEndRun.
  Joiner menus (CH7): briefing START -> MAIN_MENU + ManualReady (LoadoutChosen); CHALLENGE_SELECT/DIFFICULTY -> MAIN_MENU; BACK on a briefing
  = declined for that level (READY UP still works). Host clears ready marks on entering the briefing / level change (HostReady.ClearMarks).
  Session C1: non-story scene name -> TryLoadChallenge (keeps chosen loadout across CreateNewGame; else random stock loadout; drops campaign carry).
- Reviewed by an independent agent before release; blocker (stale ready marks) and 4 should-fix items fixed.
- Known gaps: super warning only on host; joiner local best score saved from the team score.

## 0.7.1-challenge status (2026-10-06) - installed, UNTESTED. Protocol 28.
- Installed SHA1 065e0491714b3cc7f5c0c2ebd24bc55db8fb485f (315392 bytes), verified in game folder + build-challenge. Tag v0.7.1-challenge.
- User changed the challenge death rules: infinite = spectate until all dead (run ends); countdown = respawn after the cooldown like MP,
  never ends by death (no TEAM WIPED; if nobody alive, RespawnAt a random LevelData.m_player_spawn_points entry). CoopSettings.Effective
  (Death.cs) overrides Mode in challenge; used by HostTick/LocalTick/dead state and Hud.TimerWanted. Campaign unchanged.

## 0.7.2-challenge status (2026-10-06) - installed, UNTESTED. Protocol 28.
- Installed SHA1 18bc3929f2dcacfc5e2134b8e417f01afdbc1564 (315904 bytes), verified in game folder + build-challenge. Tag v0.7.2-challenge.
- 18:14 run (0.7.1): host 18:16:20 AddPlayer conn 20 -> olmod MPRespawn_ChooseSpawnPoint.GetRespawnPointScores KeyNotFoundException ->
  no joiner player (joiner dumps netId=0 local=False netPlayers=0 all run). H5 now has a Finalizer: in co-op, swallow and use a random
  LevelData.m_player_spawn_points entry (+ NextSpawnPoint beside host). Log "[HOST] spawn point chooser failed ...".
- Joiner OnInfo opened the briefing only from MAIN_MENU; joiner was on the CO-OP screen (menu 121). Now any MENU state except
  CHALLENGE_BRIEFING/RESULTS/PLAY_GAME/PAUSE_MENU.
- Seen, harmless: joiner NRE Robot.AimInstantTarget in SpawnNewRobotNoParent for spawns arriving before its level loaded (world sync re-sent them).

## 0.7.3-challenge status (2026-10-06) - installed, UNTESTED. Protocol 28.
- Installed SHA1 6ae62e058b0f6f5ed167b2542d9b2639dd0131fe (317440 bytes), verified in game folder + build-challenge. Tag v0.7.3-challenge.
- 18:33 run (0.7.2): joiner ship spawned (fallback not needed? check), loadout chosen 3,6,2 / 2,1. Team wipe 18:39:48, HostEndRun 18:39:52,
  both PlayerHasDied -> CHALLENGE_RESULTS (LOBBY shows LEVEL RESULTS for both) but user saw spinning wrecks, locked screen. Not proven:
  results drawn while the camera was on the death path (PlayerShip.RecoverFromDeathMenu only acts when DeathPaused, which we clear first).
  OpenResults now reparents c_camera_transform + c_ui_mesh_transform to c_cam_controller, stops the rigidbody, clears bars/fade, and
  CoopWorldTick.MenuOpen=false after PlayerHasDied (X4 had set it). Log "[CHAL] results screen opened (menu ..., camera on ...)".
- Campaign: HostReady.Remind snapshots host's points on first UPGRADE_MENU in a lobby check for a story level idx>0 (new game started
  later), clears ready marks, sends offers (206) with that scene; joiner OnOffer auto-runs StartUpgrades on a new offer when in menus
  outside post-level screens (also clears ManualReady).

## 0.7.4-challenge status (2026-10-06) - installed, UNTESTED. Protocol 29 (msg 213 door states).
- Installed SHA1 6cf9cc4239e78b17a733612fc5dae32f85fa15c3 (320512 bytes), verified in game folder + build-challenge. Tag v0.7.4-challenge.
- 18:48 run (0.7.3): both logs "results screen opened (menu PLAY_GAME, camera on _cam_controller)" (menu change is deferred via
  m_next_menu_state, so PLAY_GAME there is expected), no exceptions in unity.log, user still saw no menu. Not diagnosed yet. OpenResults
  now mirrors PlayerShip.DeadUpdate 3115-3135 (m_dying/m_dead false, colliders, HUD destroyed, ui_bg_fade=2, after: bars/fade/AA off,
  camera parent = m_camera_parent + ResetCameraPosition/Sway). CoopChallenge.ResultsWatch logs game/gameplay/menu state, results UI,
  DeathPaused, bgFade, timeScale, camera each second for 6 s (from CH8 MenuManager.Update and CH9 GameplayManager.Update postfixes).
- Doors: CoopDoors (WorldFx.cs): host sends LockType/OpenForever/HasBeenOpened for all DoorBase (sorted by position) after the world
  manifest when hashes match; joiner applies if counts match. Log "[WORLD] joiner: door states from the host: N of M changed ...".

## 0.7.5-challenge status (2026-10-06) - installed, UNTESTED. Protocol 29.
- Installed SHA1 6477a93de8fc97f52d7c1cf0ab353e8fde76350d (321536 bytes), verified in game folder + build-challenge. Tag v0.7.5-challenge.
- 19:05 run (0.7.4): both "results screen opened ... camera on olcoop_spectate_cam" then "[ERROR] HUD9: NRE GameObject.SetActive in
  DrawFullScreenEffects" (c_bright_blocker_go, a Main Camera child, gone). PlayerShip.StartDying sets m_camera_parent = camera.parent
  (2841); dying while spectating stores our rig; OpenResults restored the camera to it; rig Destroy took Main Camera. Results watch
  logged only once (draw threw every frame). Fix: Spectate.SafeCameraHome (never rig/null -> c_cam_controller), applied in OpenResults
  and at Spectate.Stop (also repairs m_camera_parent for later respawns). CH14 finalizer on UIManager.DrawFullScreenEffects swallows
  exceptions in co-op. Watch logs every 0.5 s (elements, ui mesh parent/active/renderer, cam-ui distance, blocker).
- 0.7.3 lockup (no NRE, camera on _cam_controller) is still unexplained; the watch lines will show it if it recurs.

## 0.7.6-challenge status (2026-10-06) - installed, never tested (replaced by 0.7.7 the same evening). Protocol 30 (msg 194 ObjMsg + escape byte/timer).
- Installed SHA1 da079cf3b1876ee7173ae026b26c1f9444fbc501 (324096 bytes), verified in game folder + build-challenge. Tag v0.7.6-challenge.
- 0.7.5 result: the 19:48-20:05 crashes on the user's PC were TWO Overload instances (pid 12344 + 21560) both hosting on one Steam
  account. Steam P2P has one inbox per account, so packets from JosheM were split between them: truncated UNET messages
  (ReadByte out of range in PlayerInputMessage / PlayerStateToClientMessage, sz:3), "Unknown message ID 63/64/71", then NaN local
  ship -> "Screen position out of view frustum" -> Unity Crash!!! on the joiner instance. None of these errors in single-instance
  0.7.3/0.7.4 logs. Proposed, NOT done (waiting on the user): single-instance named mutex; SteamLink drops packets from peers that
  are not this instance's host/joiners.
- 20:10 3-player campaign run (JosheM host 23:00 clock, PeetzaGuest + BlownToBits joiners; sp_titan_07/08):
  - Lockdown 20:23:20: anchor netId=148; all 12 TryAround offsets rejected (no room / "inside trigger entity_trigger_box" = the
    lockdown's own trigger: TriggerBase.OnTrigger sets m_has_triggered only AFTER ActivateScriptLink) -> TrySegments seg 609,
    3 portals, 12.3 u; Peetza's pos stayed (-13.0,-102.0,44.0) for 4 min. Fix: CoopHost.FiredScript (set by HostLockdown) +
    spent one-time triggers ignored in InTrigger; TrySegments prefers segment centres with Linecast LOS to the anchor (log
    "in view" / "NOT in view of the anchor").
  - Nova: Projectile.Explode creates missile_smart_mini / missile_devastator_mini only if Server.IsActive(); W7 skipped the shooter.
    Stock Client.OnFireProjectileToClient fires these two for the local player. W7 now sends them to the shooter too.
  - Escape: host + Blown EscapeStart 20:27:06 (timer 40 -> frozen 11.4/11.3 in EXIT). Peetza: no EscapeStart until 20:27:41 (his
    reactor copy died late, during the exit flight). OB5 (ReactorDestroyed): host notes reactor (1/2 long); ObjMsg carries
    escape+timer at 1 Hz/on change; joiner in PLAYING without MustEscape calls ReactorDestroyed(long) (HostStarted), corrects timer
    when off by >1 s; joiner's own later/duplicate ReactorDestroyed is skipped. No log shows any timer reaching 0 - user's report
    ("timer went down to zero after we were out of the tube") not explained yet; asked which player and what was seen.
  - Waiting text flicker: banner set once per state (CoopStatus.Draw alpha pulses 0.5-1.0, sin 3 rad/s ~2 s period). Asked whether
    that pulse is what was seen. Not changed.
  - Challenge joiner missiles not loaded: no challenge log from this session (all three logs are campaign). The only 0.7.5 challenge
    host log (21560, double-instance session) applied JosheM's loadout with missiles=[0..] LOCKED. Asked for the joiner's log.
- Known: olmod MPTweaksOnLoadoutDataMessage KeyNotFoundException on the host (also in 0.7.3/0.7.4 logs), harmless so far.



## 0.7.7-challenge status (2026-10-06) - installed, UNTESTED. Protocol 30 (no message change from 0.7.6).
- Installed SHA1 68d2588d9d098c605ec1300aae23c85715acfa15 (325120 bytes), verified in game folder + build-challenge. Tag v0.7.7-challenge.
- User answers: all 3 heard the countdown to zero after the exit; flicker on BlownToBits (joiner) and NOT the pulse; challenge missile
  problem was JosheM's (no log).
- Countdown: host dump at next level load (23:29:06) escapeTimer=-20.2 (11.4 at DoneLevel). X7 DoneLevel prefix cleared MenuOpen, but
  DoneLevel -> ChangeGameplayState(MENUS) -> PauseGameplay -> X4 set MenuOpen again ("menu opened in co-op" logged after DoneLevel on
  all three), so X8 ran CoopWorldTick.Run (EscapeUpdate: cues to 0; below 0 in MENUS it would kill the ship - GameplayManager 1372ff,
  only EXIT is exempt). Fix: CoopWorldTick.LevelDone (set in X7, cleared in CoopFlow.ResetForLevel); X4 doesn't arm the tick then.
- Flicker: not diagnosed. Banner set once per state in Blown's log; no death logged. F13b (GameManager.Update postfix) logs every 2 s
  "status banner: drawn N of M frames, fade, bgFade, menu, gameplay, elements" while a banner is up (max 60 lines). If drawn < frames,
  the overlay element is being skipped; if equal, something else is drawing over/fading it.

## 0.7.8-challenge status (2026-10-07) - installed, UNTESTED. Protocol 30.
- Installed SHA1 4bfea96e9121ab7cb46d200f5dfd505f479c0b2c (326656 bytes), verified in game folder + build-challenge. Tag v0.7.8-challenge.
- 04:37 run (0.7.7, cm_backfire, Blown host, Peetza joiner; 2 player logs + 2 unity.log). User: frames froze; joiner missiles not loaded.
  - Freeze: both unity.logs ~1,800/2,000x NRE in GameMod.MPTeams_Projectile_FixedUpdateDynamic.Postfix (from 04:40:06 to the end).
    olmod runs it when IsMultiplayerActive && mms_creeper_colors && friendly_fire != 1 && missile_creeper owned by the local player;
    it throws on co-op creepers (m_robot_only_extra_mesh / Light). The throw aborts UpdateDynamicManager.FixedUpdateDynamicObjects
    for the rest of the list each frame. CH16 prefixes that olmod Postfix (skip in co-op unless a real MP game).
  - Joiner loadout: chosen on the briefing (weapons 0,2,1 missiles 2,0,-1,-1), TryLoadChallenge kept it, but "local loadout now"
    was all 0 / ammo 0. GameplayManager.StartLevel -> ChallengeManager.InitChallenge -> ActuallyGiveWeaponsAndMissiles(m_local_player)
    (only when !IsMultiplayerSceneLoaded) runs on the joiner's temporary SP player; Player.OnStartLocalPlayer (sets m_local_player)
    for netId=25 came 0.11 s later. CH15 (OnStartLocalPlayer postfix, VeryLow priority, joiner, challenge, not secret, once per level
    via JoinerLoadoutGiven reset in CH11) calls ActuallyGiveWeaponsAndMissiles(__instance) + CoopLoadout.SendSoon. Log "[CHAL] joiner:
    briefing loadout given ...". Not verified: the 0.7.2 note "joiner ship + own loadout" was probably never true for weapons.
  - Also seen (not changed): joiner "steam client receive NRE Robot.AimInstantTarget" x3 at 04:39:25 - robot spawns arriving while the
    joiner was still loading the scene; the world sync re-sent all 3 at 04:39:27, so no effect.
  - Flicker diagnostics: the joiner's banner was drawn every frame (243/243) in this run; Blown was host (no banner). Still open.

## 0.7.9-alpha status (2026-10-07) - installed, UNTESTED. Protocol 30. Phase name back to "alpha" (user), folder build-alpha.
- Installed SHA1 83ee716534ecc08d92f3831f49cf88cd9b4c9bed (328192 bytes), verified in game folder + build-alpha. Tag v0.7.9-alpha. 0.7.8 never tested.
- User requests: map wrong ("whole level shown like editing/observer"); host quitting a challenge to the main menu breaks;
  host should go to the main menu still hosting, joiners to READY UP; challenge briefing READY UP for joiners then a waiting screen.
- Map: GameplayManager.StartLevel (858) builds m_automap from GameManager.m_player_ship; on joiners that is the temporary SP ship
  that Player.OnStartLocalPlayer (4105-4112) destroys. CH17 (OnStartLocalPlayer postfix, joiner) rebuilds Automap with the networked
  ship. Stock: show_whole_map = (game type CHALLENGE), so a whole map in challenge is stock. NOT confirmed which mode the user saw it in.
- Host quit: stock pause menu micro_state 3 -> DoneLevel(Quit) and, outside MP scenes, no disconnect: host stayed host, joiners got
  nothing. F15 now sends FNet.Status 4 (host DoneLevel Quit from PAUSE_MENU, not SessionEnd.Leaving = STOP HOSTING/LEAVE SESSION).
  Joiner OnStatus 4: SteamLink.ReturnToMainMenu (stays connected), ManualReady=false, banner. Existing menu rejoin + host READY UP
  offer (status 3) take it from there.
- Challenge briefing: SK2 now also transpiles UIElement.DrawLevelBriefingCM ("PLAY" -> READY UP for joiners). JoinerRedirect sets
  banner "READY - WAITING FOR THE HOST TO START THE CHALLENGE"; OpenBriefing clears it; level start clears it (CoopFlow.ResetForLevel).

## 0.7.10-alpha status (2026-10-07) - installed, UNTESTED. Protocol 30.
- Installed SHA1 9b30f63c45e27feb08e4fe6d3784b51b3549430d (328704 bytes), verified in game folder + build-alpha. Tag v0.7.10-alpha. 0.7.9 never tested.
- User decision: joiner QUIT TO MAIN MENU = LEAVE SESSION. ST8 (DoneLevel prefix captures joiner + Quit + PAUSE_MENU + !SessionEnd.Leaving;
  postfix: Client.Disconnect -> ST6 SessionEnd.Leave (Steam leave, ClearRole, status) and ST2 sends BYE to the host; not connected ->
  SessionEnd.Leave directly). Stock pause-menu quit disconnects only in MP scenes, so before this the joiner stayed connected.
- Host QUIT TO MAIN MENU still keeps hosting (0.7.9 F15 status 4).

## 0.7.11-alpha status (2026-10-07) - installed, UNTESTED. Protocol 30 (msgs 210/212 same format, now per connection).
- Installed SHA1 c283018fe2564a7aebe19cfc1f8768f81b87cab4 (332288 bytes), verified in game folder + build-alpha. Tag v0.7.11-alpha.
- 05:06 run (0.7.10, host log only + unity.log, 0 exceptions besides the known olmod KeyNotFound): host died (team wipe 05:09:20,
  results OK, second run 05:09:48), spectating, "Esc while spectating: opening the pause menu" 05:10:59, DoneLevel(Quit) 05:11:03,
  status 4 sent, joiner re-verified 05:11:06 (status 4 path worked). User: ship spun wildly. Fix in F15 prefix (any co-op Quit from
  PAUSE_MENU): Spectate.Stop(null), DeathPaused=false, m_dead/m_dying cleared, rigidbody stopped.
- User decisions: joiner READY UP stays on the challenge briefing (waiting text there); separate score per player.
- CH18: MenuManager.ChallengeBriefingUpdate prefix on a joiner at sub-state START (after stock selection 0: DestroyAll,
  SetAvailable*, CopyStartingToSelected, FadeMusic) -> CoopChallenge.MarkReady, recreate LEVEL_DESCRIPTION + level texture, ACTIVE,
  selection 0. Stock INIT not reused (it calls FauxGiveWeaponsAndMissiles = loadout wiped). JoinerRedirect PLAY_GAME branch kept as a
  fallback (main menu). PostLevel.ReadyTick sends ready from any MENU state when ManualReady.
- Scores: CH19 (Robot.StartExploding prefix, host) PendingKiller = di.owner Player netId; CH20 (ChallengeManager.AddKill postfix)
  credits scored+combo and a kill; unattributed kills only count for the team. HostTick/HostEndRun send each joiner its own
  score/kills (210/212). CH21 swaps the host's own values into ChallengeScore/ChallengeRobotsDestroyed for UIElement.DrawHUD and
  DrawChallengeResults. Team totals stay in the stock fields (combo, kill upgrades every N team kills). Run-end log lists per-player
  scores. Not covered: the host's local best score (stock save) may still use the team total.

## 0.7.12-alpha status (2026-10-07) - installed, UNTESTED. Protocol 30.
- Installed SHA1 e44fef2d749e2c77f3cdc948a1cd6152375a94a0 (332800 bytes), verified in game folder + build-alpha. Tag v0.7.12-alpha.
- 05:31 run (0.7.11; host Blown pid1340, joiner Peetza pid3648): challenge run then saved campaign games (sp_outer_05 keys 3,
  sp_titan_07, sp_outer_02 keys 2). Joiner sp_outer_02: manifest "catch-up ... keys=2" 05:37:50.603 -> ApplyKeys on the temporary
  SP player; OnStartLocalPlayer netId=519 at 50.679 (new Player, m_unlock_level 0). Door om_door_02a LockType LEVEL2 (correct), so
  the joiner's own ship lacked access. Same timing as CH15. W8 (OnStartLocalPlayer postfix, joiner) re-applies CoopWorld.HeardKeys
  (max level heard via ApplyKeys; cleared by W9 at LoadLevel). Log "[WORLD] joiner: team security level N applied to our networked ship".
- Also from this run: CH15 worked (joiner challenge loadout CYCLONE/HUNTER, missiles [10,0,8,..]). READY UP on the briefing and
  per-player scores not visible in these logs.

## 0.7.13-alpha status (2026-10-07) - installed, UNTESTED. Protocol 30.
- Installed SHA1 75c6d396959d16d4a3656b4146394cbc7c0a917f (335360 bytes), verified in game folder + build-alpha. Tag v0.7.13-alpha.
- 13:38 run (0.7.12): host PeetzaGuest pid4252 (20f3ce68), joiner BlownToBits pid2692 (be433dc5; log ends 14:03:59). Challenge
  runs + results OK, campaign sp_outer_03 / sp_outer_02 with Respawn, host respawned 14:01:09, joiner died 14:01:29 (Respawn), host
  switched to SPECTATE 14:01:52 (joiner kept spectating, correct), team wipe 14:02:12 -> restart.
- Restart bug: Death DoReset -> DoneLevel(Quit) with MenuManager.m_menu_state still PAUSE_MENU (host used Esc while spectating
  earlier; m_menu_state isn't reset when the menu closes) -> F15 sent status 4 -> joiner ReturnToMainMenu, then the level arrived 5 s
  later. SessionEnd.FromPauseMenu now also requires GameManager.m_game_state == MENU; F15 + ST8 use it (ST8 would have made a
  joiner's restart = LEAVE SESSION). ST6/ST7 use it too.
- Slow joiner after the restart: joiner pos 14:02:44 (52.9) -> 14:02:59 (43.6), host view the same; before the death ~30 u / 10 s.
  Not proven (no timeScale in logs). Candidate from code: GameplayManager.Update sets SLOW_MO_AMOUNT 0.16667 while
  WheelSelectActive && !IsMultiplayerSceneLoaded; GameManager.Update 1027 Time.timeScale = SLOW_MO_AMOUNT; WheelSelectActive only
  reset in GameplayManager.Initialize and PlayerShip wheel code. N20 (GameplayManager.Update postfix, co-op, SLOW_MO_TIMER <= 0)
  forces SLOW_MO_AMOUNT 1 (logs "co-op: slow motion ... cancelled"); N21 clears WheelSelectActive at LoadLevel. Timebomb slow-mo
  (SLOW_MO_TIMER, server-sent) untouched. Dumps now log timeScale, slowMo amount/timer, wheel. If it recurs with timeScale=1,
  the cause is elsewhere (host-side copy of the joiner: check its speed in the host dump).
- UI: HU20 (UIElement.DrawMessages prefix/postfix: PreviousQuadsOffset +20% UI height while local ship dying/dead/spectating);
  CO-OP OPTIONS version line removed (user chose the version line); SM5a/b (SelectAndDrawItem / Outline prefix: fade=true for ids
  5,0,1,7 on the MAIN_MENU element when IsJoiner) + SM6 (MainMenuUpdate prefix: selection on a blocked id -> OPTIONS 2).

## 0.7.14-alpha status (2026-10-07) - installed, UNTESTED. Protocol 30.
- Installed SHA1 e20cd5a8a8090573bfba1cdc3b16bad10f1932da (335360 bytes), verified in game folder + build-alpha. Tag v0.7.14-alpha.
- User correction: on CO-OP OPTIONS remove the "CO-OP OPTIONS" title (DrawHeaderMedium), keep the version line (restored at
  UI_TOP + 52). 0.7.13 had removed the version line (my misreading of the AskUserQuestion answer context). Rest = 0.7.13.
- Open question to the user: how players with olmod outside the Overload folder start it (installer/launcher would need to find
  olmod's folder: olmod loads Mod-*.dll from GameMod.dll's folder or %OLMODDIR%; olcoop logs/settings follow its DLL).

## 0.7.15-alpha status (2026-10-07) - installed, UNTESTED. Protocol 30.
- Installed SHA1 f2b34489c674c2f92aa2a153779e22f930264eb4 (335360 bytes), verified in game folder + build-alpha. Tag v0.7.15-alpha.
- User screenshot (0.7.14, joiner): version line at UI_TOP+52 overlapped "WHEN A PLAYER DIES - SET BY THE HOST". Moved to UI_TOP+20
  (the old title position).
- User decision: installer finds olmod's folder ("most people start it from that folder or a shortcut created from it").
  installer/find-overload.ps1 now prints the OLMOD folder (olmod.exe + GameMod.dll): Overload folders (Steam libraries, common
  folders) -> .lnk files targeting olmod.exe (Desktop, common Desktop, Start Menu x2, taskbar pins, -Depth 3) -> Desktop/Documents/
  Downloads/USERPROFILE/drive roots/X:\Games and their *olmod* subfolders (-Depth 1). install.bat: target = that folder; requires
  olmod.exe + GameMod.dll there (not Overload.exe; prints a note if it's outside the Overload folder); prompt text for the olmod
  folder. uninstall.bat uses the same search (was hard-coded to the default Steam path). Launchers unchanged (cd %~dp0, olmod.exe).
  NOT TESTED: PowerShell isn't available in the cloud workspace; run install.bat on the PC (standard layout) to check.
  Not handled: olmod shortcuts with extra arguments (our launchers pass only olcoop's own), OLMODDIR set to another folder.
- README.md (Install section, my text) + installer/README.txt updated for the olmod folder.

## 0.7.16-alpha status (2026-10-07) - installed, UNTESTED. Protocol 30.
- Installed SHA1 2fe9cc5c0859de686ca30afc6e4d527e73974646 (336896 bytes), verified in game folder + build-alpha. Tag v0.7.16-alpha. No logs with this report.
- HU20: messages now placed so the TOP line (stock: newest at UI_TOP+15, older 25 higher each) is at y -218, just under
  "SPECTATING" (Hud spectate overlay, y -250, size 0.6). Only while dead/spectating.
- Spectator HUD names: UIElement.DrawHUDPrimaryWeapon/SecondaryWeapon draw LocalPlayer.CurrentWeaponName/CurrentMissileName, cached
  strings set only by the local player's UpdateCurrentWeaponName/MissileName; SpectateHud.SwapIn now calls both on the followed Player.
- Host CO-OP screen: host row = roster LEFT at x -460 (StringOffset.LEFT) + SelectAndDrawHalfItem INVITE THROUGH STEAM at x +330;
  the centered "IN THIS SESSION" block is skipped for the host (joiners unchanged).
- Map (user: campaign map all visible): not explained. Stock: Automap(show_whole_map = game type CHALLENGE); campaign marks
  VisibleOnMap from GameManager.m_player_ship.SegmentIndex every 0.5 s (MaybeUpdateAutomapVisibility, skipped while dying) via
  m_segment_visibility + door blockers; SetRenderForMap hides non-visible chunks. Mod only touches it in CH17 (joiner rebuild, whole
  = IsChallengeMode, logged "whole map=False" in campaign). F19 logs on Automap.Open: visible/total chunks, m_show_whole_map, game
  type, role, ship segment, whether it is GameplayManager.m_automap. Need: who saw it (host/joiner), level, and that log.

## 0.7.17-alpha status (2026-10-08) - installed, UNTESTED. Protocol 30.
- Installed SHA1 54f921a786ba31150980a9629052693a4d828724 (336896 bytes), verified in game folder + build-alpha. Tag v0.7.17-alpha.
- User: NEXT and INVITE THROUGH STEAM 15% right, PREV 15% left, lobby names 30% left. Read as % of the distance from the screen
  centre (UI is +-640 wide): half items +-330 -> +-380, roster x -460 -> -598 (still inside UI_LEFT -640). If the user meant % of
  the screen width, the names would leave the screen (-460 - 384) - ask before going further.

## 0.7.18-alpha status (2026-10-08) - installed, UNTESTED. Protocol 30.
- Installed SHA1 3e865a1cbdf3c5423ced4be5465b5a0f2920cb53 (336896 bytes), verified in game folder + build-alpha. Tag v0.7.18-alpha.
- User: buttons 5% further out, names 10% further left. Half items +-380 -> +-399; roster x -598 -> -630 (10% would be -658, past
  UI_LEFT -640; held at -630 and told the user).

## 0.7.19-alpha status (2026-10-08) - installed, UNTESTED. Protocol 30.
- Installed SHA1 e6f8cb2f7fe18e7dabab64766343d23b0d10b21b (336896 bytes), verified in game folder + build-alpha. Tag v0.7.19-alpha.
- User: buttons another 5% out. Half items (INVITE THROUGH STEAM, NEXT, PREV) +-399 -> +-419. Roster stays at -630.

## 0.7.20-alpha status (2026-10-09) - installed, UNTESTED. Protocol 30.
- Installed SHA1 4b593b4a175bc2a3089c464d04445cb6191a7638 (336896 bytes), verified in game folder + build-alpha. Tag v0.7.20-alpha.
- User: buttons another 5% out and "room for one more friend than 4". Half items +-419 -> +-440. Friend pages: s_per_page = fit (was
  fit - 1 when paged); PREV/NEXT drawn on the LAST friend row's y (beside the 500-wide row: row edge +-272, half items at +-440), page
  line at that row + 34 (above BACK at UI_BOTTOM-30). Note: +y is DOWN in UI coordinates (Vector2.up * n moves down).


## 0.8.0-alpha status (2026-10-10) - NEW PHASE build-standalone, UNTESTED. Protocol 30 (no network change).
- User: a modified olmod 0.5.14 breaks co-op -> olcoop ships the official olmod 0.5.14 (verified byte-identical to
  github.com/arbruijn/olmod releases v0.5.14 olmod-0.5.14.zip and to the user's installed copy: olmod.exe 3c591b23..., GameMod.dll
  1071d138..., 0Harmony.dll 9f7abd4d...). olmod is MIT (c) 2019 Arne de Bruijn: olmod-LICENSE.txt ships with it.
- Why it works without a launcher (olmod/olmod.cpp v0.5.14): olmod.exe loads 0Harmony.dll + GameMod.dll from ITS OWN folder, sets
  OLMODDIR = its own folder (GameMod reads Mod-*.dll and olmodsettings.json only from there), and finds the game via -gamedir, the
  current folder, the PARENT folder, then the Steam/GOG registry. Overload\olcoop\olmod.exe started from that folder -> parent =
  game. olmod then switches the current folder to the game folder, so -logFile must be absolute (launchers use %~dp0).
- Zip layout: install.bat, uninstall.bat, find-overload.ps1 (now finds Overload.exe + UnityPlayer.dll), README.txt, olcoop\ (payload).
  install.bat copies olcoop\*.* to Overload\olcoop, fc-verifies every file, deletes the 0.7.x root files (Mod-olcoop.dll, olcoop*.bat,
  .ico, .lnk) and moves olcoop-settings.txt; shortcuts point at Overload\olcoop\*.bat.
- OlmodCheck (CoopCore.cs): "[INIT] olmod OK/MISMATCH sha1=... GameMod=... OLMODDIR=... folder=... otherMods=..."; red warning
  under the main-menu version line and on the CO-OP screen on mismatch or extra Mod-*.dll. No host/joiner hash exchange yet
  (would need a protocol bump) - offered as a follow-up.
- On the user's PC: payload delivered to Overload\olcoop\ by the bridge; the 0.7.20 root install and the old Desktop shortcuts
  stay until the user runs install.bat from build-standalone (that run is also the installer test).

## 0.8.1-alpha status (2026-10-10) - build-standalone, UNTESTED. Protocol 30 (no network change).
- 0.8.0 tested by the user: "That worked" (standalone install).
- User: connect by IP using port forwarding, button directly under INVITE THROUGH STEAM. IpConnect.cs (IpLink):
  host half item CONNECT BY IP at (440, INVITE y + 50) [ID 2] toggles an info panel in place of the friend list (internet IP from
  http://api.ipify.org on a background thread, LAN IP via a UDP socket "connect" to 8.8.8.8 (no packet), UDP port, firewall note).
  Idle player: full item JOIN BY IP under HOST A CO-OP GAME [ID 2] -> DrawTextEntryLabeled field [ID 7] + CONNECT [ID 30];
  typing copies MenuManager.ProcessInputField rules (Input.inputString, Controls.m_disable_menu_letter_keys while the field is
  selected, Ctrl+V). Connect: host[:port] (DNS -> IPv4), CoopConfig.Port = port, SetJoinIp -> CoopClient.MenuTick Client.Connect.
- The host side needed no change: H1_ServerListen already makes the host listen on UDP CoopConfig.Port next to Steam.
- Untested: whether the UNET UDP listen accepts internet joiners through a forwarded port (only same-PC/LAN IP joins were
  ever tested, in phases 1-2). Ask for host + joiner logs ([IP], [JOIN], [HOST] lines).

## 0.8.2-alpha status (2026-10-20) - build-standalone, UNTESTED. Protocol 31.
- User 10-20 (3 players, 0.8.1): a secret level broke the game for everyone. Host log olcoop-20261020-185141: 19:22:53 [OBJ] DoneLevel
  reason=Secret -> HostReady.Gate (PlayGameUpdate INIT) "starting a level with 2 joiner(s)... waiting" -> WAITING 0 OF 2 forever.
  Joiners got no status (F15 only handled Escaped/Quit) and READY UP needs GameState.MENU. Joiner logs were not collected.
- Stock: SwitchToSecret (ScriptSecretLevel link) saves secret.dat, DoneLevel(Secret), Mission.OpenSecretLevel(Level.SecretLevel)
  from the PRIVATE Mission.SecretLevels (FindLevelIndex only searches Levels), SetPendingLevelLoad, InitCMLevelForSecret (GameType
  CHALLENGE, countdown), PLAY_GAME. End: ChallengeManager countdown/quick exit -> TeleportSequenceStart -> TeleportSequenceUpdate ->
  ReturnFromSecret (DoneLevel(Secret), LoadGame secret.dat, PLAY_GAME_RETURN_FROM_SECRET; Gate(returning=true) already passes).
- Secret.cs: F15 Secret -> status 5 + HostReady.SkipGateForSecret; joiner status 5 -> CoopSecret.OnHostSwitch (AwaitLevel);
  C1 -> CoopSecret.TryLoad (FieldInfo Mission.SecretLevels, SetPendingLevelLoad by reflection, m_player_data, InitCMLevelForSecret);
  SW1 joiner SwitchToSecret -> ExitRequest kind 3 (host: CoopSecret.HostRequest -> SwitchToSecret(null)); host SW1 stashes
  CoopWorld history/destroyed/keys (WorldSync.StashForSecret), restored after BuildRegistry of the same scene; SW2 joiner
  ReturnFromSecret blocked (black screen, waits). F5 still sends the host's end-of-secret teleport to joiners (that's what runs SW2).
- Watch in the next test: joiner loadout in the secret level (stock gives secret weapons in InitChallengeForPlayer to the temporary
  ship; the networked ship replaces it ~0.1 s later), joiner deaths in the secret level (host ship m_cannot_die; joiners use co-op
  death modes), return position/state. Need all three logs.

## 0.8.3-alpha status (2026-10-20) - build-standalone, UNTESTED. Protocol 31.
- User (VR): black headset after the host's PLAY / joiner READY UP until all are ready. Cause: P1 gate holds PlayGameUpdate INIT before
  its LOADING element is created (log: elements=0 bgFade=1.00); CoopStatus is an OVERLAY element (slot 3) drawn by
  UIManager.m_overlay_camera, which the headset doesn't render (stock DrawOverlay also skips its fades when VRActive).
- Fix: CoopStatus.ShowPanel (UI element type 125, url[0] menu surface) only when GameplayManager.VRActive, created from the host gate's
  hold path and the joiner gate's wait path; removed by CoopStatus.Clear (host release) and C1's UIManager.DestroyAll (joiner).
  Log line: "VR: status banner also shown on the menu surface". Other overlay-only texts (respawn countdown, spectating label?) may
  have the same VR problem - not reported yet; check in VR.

## 0.9.0-alpha status (2026-10-21) - build-standalone, UNTESTED. Protocol 32.
- Contributor patch by Lukas Denda ("0.8.2-alpha: play with anyone ... + hits judged by the player who sees them", written on 0.8.1).
  User: "bring in the whole patch", numbered 0.9.0. Applied with git am (author kept: Lukas Denda; committer Blowntobytes); code
  applied without conflicts on 0.8.3, docs/VERSION resolved by hand, protocol 31 -> 32 (ours used 31 for secret levels).
- New msgs: 214 RobotHit J->H (Robots.cs P6/RobotHostNet.OnHit), 215 ShipHit J->H (Combat.cs H1/CoopShipDamage). Msg 169 FireBatch
  now on the RELIABLE channel. P21 transpiles Projectile.ProcessCollision/OnTriggerEnter: NetworkManager.IsServer() -> IsServer()||joiner.
- Steam lobby is now k_ELobbyTypePublic with lobby data pin/host/listed/protocol; CO-OP screen ids 31 (VISIBILITY), 32 (JOIN WITH PIN).
- Test points (from the contributor): robot death explosions still hurt a nearby joiner; destroyable buttons take no double damage
  from a joiner; nova/devastator fired by a joiner still damage robots (bomblets stay host-judged). Also watch: lag spikes under
  heavy robot fire with packet loss (reliable channel 0 shared with spawns/deaths/world), joiners never immune to robot shots,
  friends' Steam invites still work, open-games list shows the session, PIN join, PIN typing with a physical keyboard in VR.
- Trust note: joiner-reported hits are trusted (fine for friends; a modified client in a public lobby could cheat).
- User idea: a VR pop-up keyboard for the PIN (like the RoR2 VR mod) - not built.

## 0.10.0-alpha status (2026-10-21) - build-standalone, UNTESTED. Protocol 33.
- User: ProperSave-style (thunderstore KingEnderBrine/ProperSave): rehost, same players join, level from the start, everyone's loadout back.
- Saves.cs (CoopSaves): SV1 postfix SaveLoad.SaveGame(int slot, bool between_levels) [TargetMethods - VerifyPatches can't pick
  overloads from the attribute] writes olcoop-saves\<pilot>-slot<N>.txt: "level=<file>" + "id|name|base64(LoadoutMsg)". Ids:
  "steam:<SteamID>" (SteamConnection.Peer) or "pilot:<NAME>" (CoopHud.NameOf, IP joiners). Data = CoopLoadout.CaptureOf(host copy),
  cached every 2 s in a level (SV4; cleared at LoadLevel, SV6) because the between-level autosave (GameplayManager ~2122,
  SaveCheckpoint(between_levels: true), coroutine at end of frame) runs after the level ended. Stock saves: slot 0 autosave/checkpoint,
  8 quicksave, others manual.
- SV2 postfix SaveLoad.LoadGame(int) (Success / Between_Levels_Success) loads the file as pending; SV3 CreateNewGame(saved=false) drops
  it. CoopLoadout.OnLoadout -> CoopSaves.HostOnLoadout: first report per id in the saved level -> msg 216 (H->J LoadoutMsg);
  joiner OnRestore -> CoopLoadout.ApplyLocal (Apply local, energy cap, drops carry) + SendSoon (host copy updated by msg 170).
- Not done: challenge mode (skipped), restoring the joiner's ship POSITION for mid-level saves (they spawn next to the host).

## 0.10.1-alpha status (2026-10-21) - build-standalone, UNTESTED. Protocol 33 (msg 216 unchanged).
- User redesign of 0.10.0: NO between-level save; any load = beginning of the level with everyone's start-of-level loadout; the
  group must match EXACTLY (subset/superset = no save; a new group = nothing to load).
- Saves.cs rewritten: record per level start (Recordable = host, mission, not challenge/secret/_EDITOR). Host data =
  GameplayManager.m_level_start_player_data (RESTART LEVEL's snapshot, JSON, base64 in file); joiner data = first msg-170 report of
  the level (CoopLoadout.OnLoadout -> CoopSaves.HostOnLoadout(conn, m)). Written once when every verified joiner reported, or at 20 s.
  Key = sorted ids (host MyId = steam:<own id> / pilot:<NAME>; joiners IdOf), file olcoop-saves\party-<fnv32(key)>.txt (key stored
  inside and checked). Skipped right after a return from a secret level (SV6 prefix sees Level.IsSecret).
- Load: CO-OP screen ID_LOADCOOP (33) "LOAD CO-OP GAME: <LEVEL>" (SaveForSession re-checks the group every 0.5 s) -> CoopSaves.Load:
  GameManager.OpenMission(mission), DifficultyLevel, CreateNewGame(mission, idx), PLAY_GAME (ready gate as usual). Host: HostTick ->
  HostShipStarted -> m_local_player.Deserialize(saved JSON) once m_level_start_player_data exists (also replaces it, so RESTART LEVEL
  keeps the restored loadout). Joiners: msg 216 on their first report (unchanged). No recording in a level loaded from the save.
- SV8 greys main menu 5 / pause 4, SV9 blocks ChangeMenuState(LOAD_MENU) (param name new_state - VerifyPatches caught "state").
- Untested points: host Deserialize after StartLevel (weapons selection, hp), joiner IdOf for IP joiners before their name arrives
  (key null -> button greyed until it does), NG+ mission lookup (OpenMission by file name).

## 0.10.2-alpha status (2026-10-21) - build-standalone, UNTESTED. Protocol 33.
- User: host right column (half items, x 440, 50 apart): LOAD GAME (ID 33, faded when SaveForSession()==null; "SAVED: <LEVEL>"
  at top-30 when there is one), INVITE THROUGH STEAM (1), CONNECT BY IP (2), PUBLIC/PRIVATE (31, SteamLink.Listed), PIN line +44.
  The centred LOAD CO-OP GAME and VISIBILITY items are gone.

## 0.10.3-alpha status (2026-10-21) - build-standalone, UNTESTED. Protocol 33.
- User: 2 friends per page. Host pos.y after the roster row was max(right column bottom + 70, roster + 20); the 4-button right column
  pushed the list ~220 px down. Now pos.y = top + 10 (IP panel open: old rule). Expected: top = -44, rows from y 0, fit = 6
  (room 289 / 50 + 1). Rows +-272 wide vs right column half items at x 440 and roster text from x -630.

## 0.10.4-alpha status (2026-10-21) - build-standalone, UNTESTED. Protocol 34.
- Logs: host olcoop-20261021-175620 (0.10.3, 3 players, ~3 h), joiner olcoop-20261021-220822 (other PC's clock ~1 h ahead).
  Investigated in parallel (read-only agents), each finding checked in code before the fix.
- Map reveal: discovery data fine (F19: 66/144 host, 41/158 joiner). Cause: X9 world tick behind the map -> RobotManager.Update ->
  ChunkManager.ActivateChunks re-enables chunks Automap.SetRenderForMap hid. F20 postfix on ActivateChunks re-hides !VisibleOnMap
  chunks while AutomapActive (logs "automap: re-hid N undiscovered chunk(s)").
- Cloak: stock Robot AI cloak checks read GameManager.m_local_player.m_cloaked (host). CoopTargets.Push now copies the target joiner's
  m_cloaked into the host Player's plain field, Pop restores (P4/P5 finalizers). Not covered: Projectile homing / MaybeAwakenRobots.
- Points: joiners kept their own count (Combat.Merge carry). PostLevel.OnOffer: first offer while in LEVEL_RESULTS/STATS/DEBRIEF/NONE
  sets the joiner's points to the host's. Host side unproven: stock LevelStart.Start sets Networkm_upgrade_points from the level's
  starting values - new [POINTS] lines (P0_LevelStartPoints) show before -> after on every machine. Fix the host side from those.
- Time bomb: olmod GameMod.CreeperSyncExplode.Prefix held client explosions of creeper/timebomb for msg 131 (never sent to co-op
  joiners) until lifetime < -4 s. N22 skips that prefix in co-op (NetcodeFixes.cs).
- Thunderbolt: Projectile.Fire flag (2D sound) = owner is local only while IsMultiplayerActive, which F7 turns off. N23a/b make
  SFXCueManager.PlayThunderboltFire non-2D for remote owners (only the Thunderbolt uses that flag).
- Lockdown: HostLockdown now stores CoopLockdownRoom (RoomOf(first LockdownRobotSpawns robot or the script)) and regroups 1 s later
  in CoopFlow.LockdownTick around CoopLockdownRoom.LivingInside(). Nobody alive inside: Respawn mode -> Death.HostTick respawns a
  player who died inside next to a living one inside or around where they died (RespawnNearSpot); other modes -> Regroup around the
  dead ship inside (pull-in, checked every 1 s). Room forgotten when LockdownActive and LockdownBoss are both false.
- Map teleport: MapTeleport.cs. Tap (<0.25 s) FIRE_WEAPON cycles alive players, tap FIRE_MISSILE teleports (stock zoom keeps the
  hold). Host: CoopFlow.HostTeleportNextTo (SpotNear + MoveShip + FNet.Teleport kind 9 to a joiner); joiner: msg 217 J->H. Map closed
  via Automap m_automap_state=EXIT + m_state_timer + DestroyType(MAP_HUD). Prompt drawn in UIElement.DrawMapHUD postfix.

## 0.10.5-alpha status (2026-10-21) - build-standalone, UNTESTED. Protocol 34.
- USER RULE 10-21: keep test builds on 0.10.x (bump the last number, also for features) - "too many new numbers for test players".
- Homing: Projectile.HasAuthorityToFindTarget (client) = only while m_cur_target == null; co-op never propagates targets, so a
  joiner's robot-missile copy locked on the joiner never re-ran FindPlayerTarget (the only cloak check). N24 postfix on
  Projectile.TargetAlive: false when the target Player (m_cur_target_player, or the target transform's PlayerShip) is m_cloaked.
- Sound survey (Projectile/PlayerShip/Player 2D cues): only PlayThunderboltFire depended on IsMultiplayerActive inside an SP-rules
  scope (fixed 0.10.4 N23). All other weapon/ship 2D cues are behind isLocalPlayer. Unguarded: Projectile.cs:1105 timebomb
  slow-mo start (wep_missile_timebomb_on, 2D for everyone) - same as stock MP; left as is (global slow motion).

## 0.10.6-alpha status (2026-10-21) - build-standalone, UNTESTED. Protocol 34.
- 0.10.4 and 0.10.5 CRASH ON STARTUP (user; unity.log 21:50:50): native crash in Harmony.PatchAll -> Memory.GetMethodStart ->
  RuntimeMethodHandle.GetFunctionPointer -> SFXCueManager..cctor -> ReadPresetData -> Resources.Load. Patching ANY SFXCueManager
  method at mod load runs its static constructor too early. RULE: never Harmony-patch Overload.SFXCueManager (or any class whose
  static constructor touches Unity: check the .cctor in refs before patching). VerifyPatches can't catch this.
- N23b (prefix on PlayThunderboltFire) replaced by a transpiler on Projectile.Fire (N23a) that reroutes the call to
  N23a_RemoteFire.ThunderFire(in_2d && !Remote, str, pos). Logs "[INIT] remote Thunderbolt fire sound: 1 call(s) rerouted".
- Other 0.10.4/0.10.5 targets checked: ChunkManager/SaveLoad static ctors only allocate arrays; LevelStart, Projectile, UIElement,
  GameplayManager, Automap have none.

## 0.10.7-alpha status (2026-11-06) - build-standalone, UNTESTED. Protocol 34 (no new messages).
- Workspace was reset before this build: repo restored from publish/olcoop-latest.bundle (0.10.6, ea99213), Mono reinstalled, all
  105 Overload_Data/Managed DLLs + GameMod.dll/0Harmony.dll restaged, VerifyPatches rebuilt (0.10.6 re-verified: 319, 0 problems).
  refs/ (decompiled source) was NOT regenerated - run tools/decompile/build-and-run.sh before work that needs it.
- User: JOIN IN PROGRESS check box. CoopSettings.JoinInProgress (default true, olcoop-settings.txt joininprogress=on|off).
  CoopRun (Session.cs, ticked from GameManager.Update): Active from the host's first level (LevelIsLoaded + GAMEPLAY) until the host
  is on MAIN_MENU in MENU state; Roster = CoopSaves.IdOf of every verified joiner seen in a level. CoopHost.OnHello rejects (same
  REJECT| path as version mismatch -> joiner stops retrying) when JoinInProgress is off, the run is active and the id is not in the
  roster (unknown id = IP joiner before its name arrives -> treated as new). Host UI: half item ID 34 under PUBLIC/PRIVATE; PIN
  line moved under it.

## 0.10.8-alpha status (2026-11-08) - build-standalone, UNTESTED. Protocol 35.
- Logs (testers on 0.10.3): host olcoop-20261108-151519, joiner olcoop-20261108-151938.
- Secret: host SwitchToSecret ran at 15:36:39.214 (joiner request), 15:36:39.287 (Level already cm_caverns, SecretLevel '': stash
  overwritten with cm_caverns lists) and 15:38:33.554 (2.6 s after the return LoadLevel sp_outer_02: stash overwritten with empty
  lists, secret.dat saved from a half-loaded level, second cm_caverns visit). Final return 15:40:53: "restored catch-up lists
  (scripts=0 destroyed=0)" -> joiner "catch-up destroyed=0" (switches intact). Caller of the repeats not logged (likely the
  ScriptSecretLevel trigger firing again for a ship inside it). Fix: CoopSecret.BlockReason in SW1 (host): IsSecret, empty
  SecretLevel, <15 s since switch/return, level already visited (s_visited, cleared by SW3 postfix on another level / SW4 new game),
  not PLAYING. Host HUD loss after the final return: no error logged; attributed to the half-loaded secret.dat - unproven.
- Robots: sp_outer_03 15:58-16:03 joiner "unknownId=3" every window = 3 live host robots never spawned on the joiner (cause not
  logged). The 94 unknown at 15:41:03 were the restored save's inactive robots (host n=133 inactiveAtInit=93 vs joiner 93), harmless.
  Fix: RobotJoinNet.AskForRobot on unknown state id (after WorldSynced, once per id per 3 s) -> msg 218 -> RobotHostNet.OnNeedRobot
  SendSpawnNow if alive. Logs the ids so the cause can be found next time.

## 0.10.9-alpha status (2026-12-05) - build-standalone, UNTESTED. Protocol 36.
- Logs (0.10.8, 12-02): host olcoop-20261202-211432 (_host), joiners -211631, -215839, -220000, -220128, -220342 (same joiner, rejoins).
- Decompiler: ILSpy can't be installed here (dot.net and api.nuget.org are blocked by the workspace proxy; dotnet-sdk-8.0 installed from
  Ubuntu apt works but can't fetch tools). Read game code with `ikdasm Assembly-CSharp.dll > /tmp/claude-0/ac.il` (and GameMod.dll ->
  gm.il). USER RULE (12-05): ask before downloading/installing anything new.
- Escape timer: GameplayManager.EscapeUpdate kills the local ship once at EscapeTimer<0 (m_escape_count=-1). Host log 21:57:30-21:58:30:
  timer -53.9, never ended. Fix: CoopDeath.HostTick schedules reset "THE ESCAPE TIMER RAN OUT" (MustEscape, !EscapeAlien, not challenge,
  not secret level).
- Restart loadout: joiner 22:57:48 CreateNewGame on same level -> wlevel all 1. Fix: CoopLoadout.s_level_start (captured when the
  loadout is first sent each level) re-applied as carry when C1 loads the SAME level from inside it (Session.cs RestartingLevel).
- Stats: results read m_secrets_found/not_found, m_cryos_picked_up, m_powerups_pickedup (List<StatsPowerupInfo>), m_game_time_elapsed,
  *_mission. Stats.cs: host DoneLevel(Escaped) -> msg 219; joiner writes them every frame while not PLAYING/EXIT until LoadLevel.
- Turrets: PropReactorTurret targets GameManager.m_player_ship (local only). H1: joiner reports turret hits (robotId 0xFFFF, owner null
  on host); host blocks turret damage to remote ships unless ApplyingReport.
- Energy sockets: AlienTriggerEnergyWeak -> Player.AddWeakEnergy(15*dt, 10) [Server]. olmod MPSniperPacketsAddWeakEnergy postfix
  sends msg 135 always; olmod client sets Min(e+amt, 10). N25 skips that postfix in co-op; N26 tops up the joiner locally.
- Wall bumps: PlayerShip.PlayLevelCollideSound plays 2D for any ship. N27: local ship only.
- Banner flicker: frames drawn 243/243 every report, so the flicker was element m_alpha. Banner text now UIManager.DrawStringAlignCenter
  with its own alpha (0.45-1.0, 2.5 rad/s); the 2-s report logs "elementAlpha min-max" to confirm.
- Leave between levels: CoopStatus.LeaveTick - joiner, banner up, menu LEVEL_RESULTS/UPGRADE_MENU/LEVEL_BRIEFING/PLAY_GAME/SAVE_MENU,
  hold Esc or CCInput.MENU_BACK 2 s -> SessionEnd.LeaveNow. Logs [UI] holding / released / left.
- Death message: host HostTick first death -> AnnounceDeath (HUD on host unless own ship) + msg 220 "netId|NAME"; joiner skips own.
- Invisible robots: 0.10.8 ask/re-send worked (host "spawn re-sent", 33+58 asks; "not alive here" for dead ones). Added
  RobotJoinNet.CheckVisible (revealed on host but GO off / all renderers off and not cloaked -> turn on + log). Cause still unproven.
- Not changed: olmod "steam server receive: KeyNotFoundException ... MPTweaksOnLoadoutDataMessage.ClientModifiersValid" once per level
  on the host (olmod's loadout tweak lookup for a co-op joiner) - harmless so far, not investigated.

## 0.10.10-alpha status (2026-12-05) - build-standalone, UNTESTED. Protocol 36 (no new messages).
- Log: joiner olcoop-20261204-214738 (0.10.8, sp_alien_14 boss). User feedback on 0.10.9 items 1/2/5/8/9.
- Leave: hold-Esc removed (user). CoopStatus.uiLeaveButton (element type 126) created by LeaveButtonTick for a joiner in LEVEL_RESULTS/
  UPGRADE_MENU/LEVEL_BRIEFING/PLAY_GAME/SAVE_MENU; SelectAndDrawItem id 199 at UI_LEFT+230, UI_BOTTOM-150 (0.10.11, user: was too low); F30 prefix on
  MenuManager.Update: MouseSelectUpdate + PushedSelect -> SessionEnd.LeaveNow. Keyboard/controller up-down can't reach it (stock menu lists).
- Boss: Robot.Start does c_go.SetActive(false) when m_init_hidden; BOSS3B prefab has it set. OnSpawn clears m_init_hidden when the host
  sent hidden=false. CheckVisible no longer skips m_init_hidden robots.
- Energy center = TriggerEnergy.OnTriggerStay (server only, AddEnergyDefault 15*FRAMETIME_FIXED, returns false at host-copy energy>=100,
  olmod forwards only on true). N28: host trigger only for its own ship; joiner charges its own locally.
- Upgrade points: HostReady.TrackUpgradeScreen records the host's points on entering UPGRADE_MENU outside a level end (any joiners or
  none); Remind's lobby offer uses them.
- Host restart: stock StartLevel restores m_level_start_player_data when m_restarting_level (host's real ship exists at StartLevel in
  the 12-02 log). D20 logs "host: restart - our loadout" and re-applies if the flag is still set.
- Final cutscene: CoopStatus.FinalCinematic (GameplayManager.IsLastLevel && not PLAYING) hides the banner and the LEVEL COMPLETE HUD line.
- Item 1 (black screen after secret level + countdown): same as 12-02, covered by 0.10.9's escape-timer restart (testers were on 0.10.8).

## 0.10.11-alpha status (2026-12-05) - build-standalone, UNTESTED. Protocol 36.
- Only change: LEAVE SESSION button position UI_LEFT+230, UI_BOTTOM-150 (user screenshot: too low, clipped at the left edge).

## 0.10.12-alpha status (2026-12-05) - build-standalone, UNTESTED. Protocol 36.
- VR keyboard (VrKeyboard.cs): all text input reads Input.inputString (stock: MenuManager.PilotNewUpdate, MenuManager.ProcessInputField
  [MpMatchSetup password, GameOn codes]; chat PlayerShip.UpdateChatMessage NOT included). VK3 transpiles those to VrKeyboard.InputString()
  (marks "listening" this frame + appends pending virtual keys); CoopScreen.ReadPinKeys and IpLink.ProcessInput call it directly.
  Open = VRActive && listened within 2 frames && game state MENU && not closed by DONE. Element type 127 (menu surface, like the VR
  status panel). VK1/VK2 prefixes on Controls.JustPressed/IsPressed return false for MENU_UP/DOWN/LEFT/RIGHT/SELECT while open (Bypass
  for our own reads). Controls .cctor is plain data (safe to patch, unlike SFXCueManager). MENU_BACK not captured. Keys drawn at
  y 70..270 (screen centre); layout may need moving once seen in the headset.

## 0.10.13-alpha status (2026-12-05) - build-standalone, UNTESTED. Protocol 36.
- User test 0.10.12 (new pilot screen): stick + D-pad left the keyboard; keyboard transparent. Cause: UIManager.ControllerMenu uses
  Controls.JustPressedMenuDirection() / MenuDirection(), which read m_input_count[45..48] directly. VK6/VK7 block them while open
  (PushedSelect = JustPressed(MENU_SELECT 49) / MENU_BACK 50, already handled). Panel: DrawFrameFullCenter(centre,5,5,350,165,black a=1,
  tex 12) x3 + DrawFrameEmptyCenter(centre,14,14,350,165,m_col_ub2,8) (stock dialog calls use these textures). Key label BACKSPACE.

## 0.10.14-alpha status (2026-12-05) - build-standalone, UNTESTED. Protocol 36. (Section written 12-09: the 0.10.14 release step skipped
## the docs - `grep -ci warning` printing 0 exits 1, which stopped the && chain. Don't chain doc steps after grep -c.)
- User screenshots 0.10.13: other menus' text over the keyboard; fill covered ~360x190 (DrawFrameFullCenter middle_w/h = FULL size).
  Elements draw in ascending m_sort order but text renders in its own layer above quads -> panels can't hide text. VK8: UIElement.Draw
  prefix (Priority.First) skips every element except the keyboard while open. Previews via VrKeyboard.SetPreview: VK9 PilotNewUpdate
  postfix (MenuManager.m_new_pilot_name), VK10 ProcessInputField postfix (ref s, title, hide), IpLink.ProcessInput (HOST IP),
  CoopScreen.ReadPinKeys (JOIN WITH PIN). Dialog: panel 760x470 at (0,40), title y -165, preview box y -112, keys from y -20 (64x52).
- Open (user 12-05): underscore key does nothing - pilot names accept only characters the menu font has (IsPrintableChar), IP/PIN
  fields reject '_'. Asked user: remove it or replace it. No answer yet.

## 0.10.15-alpha status (2026-12-09) - build-standalone, UNTESTED. Protocol 36.
- Logs (0.10.14, VR host BlownToBits + joiners JosheM, void-citizen): host olcoop-20261209-192417, joiner -222437 (clock +3 h).
- Container was reset 12-09: Managed DLLs + GameMod.dll restaged from C:\Program Files (x86)\Steam\steamapps\common\Overload,
  vp.exe rebuilt with `mcs -out:/tmp/claude-0/vp.exe tools/VerifyPatches.cs`, IL dump via ikdasm (no ILSpy available).
  dist/ and publish/ are not in git: recreate publish/ (mkdir) before `git bundle create publish/olcoop-latest.bundle --all`.
- Boss: sp_alien_15 BOSS3 id 0. Joiner: "apply death id=0 type=BOSS3 visible=False"; no "revealed id=0" and no CheckVisible lines
  for it; spawned BOSS3B copies visible=True. Host: LockdownBossBegin -> RevealRobot. RobotManager.ActivateRobot culls (SetActive false)
  robots not in RobotInRelevantSegment, which uses m_current_segment while m_believed_valid_current_segment (puppets never update it).
  Fix: ApplyFields sets m_believed_valid_current_segment=false; BW1 prefix on ActivateRobot keeps m_is_boss puppets active; BossWatch
  logs [BOSS] every 5 s. Best fit to code + log, NOT proven (why CheckVisible never logged id 0 is unexplained) - confirm with [BOSS].
- Host "mirrored text in the ending" (VR host): nothing of olcoop draws during the final LEVEL_RESULTS (FinalCinematic hides the
  banner); asked user for a screenshot / which text.
- Seen, not changed: joiner conn 21 re-sent its hello every 10 s while waiting on the results screen ("was in this run; rejoining").

## 0.10.16-alpha status (2026-12-09) - build-standalone, UNTESTED. Protocol 36.
- User (12-09): the boss was invisible for BOTH joiners, they took its damage but could not damage it (joiner hits are judged on the
  joiner's own copy: a switched-off copy has no collider). 0.10.15 culling theory is UNPROVEN - user rejected it; wait for [BOSS] lines.
  Facts: host death id=0 BOSS3; joiner rx entries=0 until the fight (no robot updates at all before 23:03:50), then ~75/5 s.
- User: the mirrored final-cutscene text is the MOD's fault (vanilla VR + flat players fine). The text is not in Assembly-CSharp (scene).
  Host (VR) died/spectated 3x in sp_alien_16 (camera taken from VR_death_cam_parent). Spectate.MoveHud(false) re-parented
  c_viewer.c_ui_mesh_transform under c_cam_controller at identity instead of its original parent/local transform. 0.10.16 saves and
  restores parent + localPosition/Rotation/Scale and logs both. Whether the cutscene text is drawn on that surface is NOT proven.

## 0.10.17-alpha status (2026-12-20) - build-standalone, UNTESTED. Protocol 36.
User report (host, 0.10.16): starting a new campaign at level 16, after the upgrades there was no continue and no "waiting" banner;
the host also loaded in much faster and was attacked before the other player had loaded.
- Missing banner, found in the host log: level 16 (sp_alien_16) is the campaign's last level. 0.10.10 hid the co-op banner on the
  last level whenever you weren't flying (so the "LEVEL COMPLETE" text wouldn't sit over the final cutscene). That also hid it on the
  upgrade screen and ready gate before level 16: the log shows "WAITING FOR PLAYERS - 0 OF 1 READY" set but "drawn 0 of 243 frames".
  Now the banner is hidden only after the last level has been completed (logged: "campaign's last level completed").
- New: when a level starts, the host waits for every joiner to load in. Banner "WAITING FOR OTHER PLAYERS TO LOAD"; the host's ship
  can rotate but not move, and robots are paused (their AI is switched off, the same switch the game itself has). It ends when every
  joiner has a ship in the level, when they disconnect, or after 120 s. Logged as "still loading; ship held" / "load wait over".
  Limitation: only the host is held. With 3-4 players, a joiner who loads before another joiner can move (robots are still paused).
- Code: LoadWait.cs (LW1 FixedUpdateProcessControls pre/postfix zeroes the local ship velocity; LW2 StartLevel; LW3 GameplayManager.Update tick; LW4 DoneLevel), status code 6. LevelFlow.cs: CoopStatus.FinalDone set by F31 (DoneLevel Escaped on IsLastLevel), cleared by F32/F33.
- Open: invisible boss [BOSS] test, mirrored ending text test, VR keyboard underscore key decision, host KeyNotFoundException in olmod MPTweaksOnLoadoutDataMessage.ClientModifiersValid (seen at 08:09:35, not investigated).

## 0.10.18-alpha status (2026-12-20) - build-standalone, UNTESTED. Protocol 37.
User report (0.10.17 test): all players should be held, not just the host; and the host's ship was still seen flying around while
the other player was loading.
- Found in the 0.10.17 logs: the host's hold did start ("1 joiner(s) still loading; ship held") but ended about 3 s later, when the
  joiner's ship was created on the host ("AddPlayer request from conn 20" -> "load wait over"). The joiner's log shows it was still on
  its loading screen after that (ship created 08:42:27.6, playing at 08:42:30.6 - the game waits ~3 s for lighting). So the hold ended
  too early. Whether the ship was really stopped during those 3 s isn't shown by the logs; this build logs the held ship's speed.
- Now each joiner tells the host when its level is actually playing (new message 221). The host holds until every connected joiner
  has said so (or 120 s), and tells the joiners to hold / release (new message 222). Every player's ship is held (can rotate, can't
  move), everyone sees "WAITING FOR OTHER PLAYERS TO LOAD", robots stay paused on the host. Protocol is now 37.
- New log lines: "joiner: our level is playing; told the host", "host: conn N has loaded and is playing", "load wait: our ship held,
  speed X pos (...)" once a second while held, "load wait over".
- Code: LoadWait.cs rewritten (MsgReady 221 J->H, MsgHold 222 H->J, LW7/LW8 handler registration). 0.10.17 banner-on-last-level fix: user did not report on it yet.

## 0.10.19-alpha status (2026-12-20) - build-standalone, UNTESTED. Protocol 37.
User report (0.10.18 test): the load wait worked; other players' ships skip a lot, even on LAN.
- Load wait: the host log showed the held ship still drifting at 0.33 units/s (about 2-3 units over the wait). The ship's position is
  now pinned for the whole wait, not just its speed zeroed. Rotation is still free.
- Skipping remote ships: the cause is NOT known - nothing in the current logs measures it. New "[SMOOTH]" line every 5 s on every
  machine, per remote ship: frames, frames it moved, longest run of frames it stood still, biggest single-frame jump, fps.
  Smooth = moved on nearly every frame. Skipping = long still runs then big jumps. Those numbers will show which side is at fault.
- Seen in the logs, not changed: olmod's KeyNotFoundException in MPTweaksOnLoadoutDataMessage on the host when a joiner's loadout
  arrives (each level start, no visible effect so far); on the joiner, 3 NullReferenceExceptions in Robot.AimInstantTarget when the
  host's challenge robots arrived before the joiner had loaded the level (all 3 robots were re-sent and appeared after loading).
- Code: LoadWait.HoldShip pins rigidbody.position; ShipDiag.cs (SD1 GameManager.LateUpdate).

## 0.10.20-alpha status (2026-12-20) - build-standalone, UNTESTED. Protocol 37.
User report (0.10.19 test): on the host, the joiner's ship looked smooth; on the joiner, the host's ship was jittery when strafing.
- The 0.10.19 [SMOOTH] lines agree. Host's view of the joiner: biggest single-frame jump 0.03-0.20 while flying, moving on almost
  every frame. Joiner's view of the host: biggest jumps 0.32-0.51 (2-3x larger) with some frames standing still - uneven motion on
  the host -> joiner path only. The cause is NOT known yet.
- New: every 5 s each PC logs its own physics ticks per second, fixedDeltaTime and VR on/off; the joiner also logs how many ship
  updates (snapshots) arrived from the host and the shortest/longest gap between them. That shows whether the host sends too few or
  uneven updates, or whether they arrive evenly and the joiner's smoothing is at fault.
- Code facts (IL): ship snapshots are sent once per host physics tick (PlayerShip.FixedUpdateAll -> Server.SendSnapshotsToPlayers, replaced by olmod MPNoPositionCompression prefix); joiner input once per joiner tick. GameManager.Update sets 60 Hz fixed only when IsMultiplayer; co-op is isMP=False so flat = adaptive 40-120 Hz, VR = 90 Hz. Proposed (not done, needs user OK): force 60 Hz in co-op.
- Code: ShipDiag.cs SD2 (Client.OnPlayerSnapshotToClient), SD3 (olmod OnNewPlayerSnapshotToClient), SD4 (PlayerShip.FixedUpdateAll).

## 0.10.21-alpha status (2026-12-20) - build-standalone, UNTESTED. Protocol 37.
User request: check GitHub for a newer olcoop on launch and suggest updating, the way olmod does.
- Done the same way as olmod (checked in olmod's code): when the game starts, olcoop asks GitHub for the list of olcoop releases
  (github.com/Blowntobytes/olcoop, 10 s timeout) and compares the newest release's version number with the one running.
- If GitHub has a newer one, the main menu shows "OLCOOP UPDATE AVAILABLE" and a "GET OLCOOP x.y.z" button on the right side, under
  olmod's own update notice. The button opens the olcoop releases page in your browser. Nothing is downloaded or installed for you.
- No internet, GitHub down or rate-limited: nothing is shown; the log says why ("[UPDATE]" lines).
- Includes 0.10.20's [SMOOTH] network timing diagnostics.
- Code: UpdateCheck.cs (UC1 GameplayManager.Initialize -> UnityWebRequest coroutine on GameManager.m_gm; UC2 UIElement.DrawMainMenu draws at UI_RIGHT-10,-85 and button id 41 at UI_RIGHT-140,225; UC3 MenuManager.MainMenuUpdate opens the page). build.sh now references UnityEngine.UnityWebRequestModule. olmod reference: GameMod.VersionHandling (OlmodVersion, PCheckNewOlmodVersion on GameplayManager.Initialize, PVersionDisplay, PHandleOlmodUpdateSelect id 12).
- Unverified: on-screen position (needs a screenshot) and controller reachability of button 41. GitHub latest is still v0.10.11, so the notice can only be seen after a newer public release.

## 0.10.22-alpha status (2026-12-20) - build-standalone, UNTESTED. Protocol 37.
User: olmod update notifications must be hidden - olcoop ships its own olmod and updating it by hand would break olcoop.
- olmod asks GitHub for the newest olmod at launch and keeps the answer; its "OLMOD UPDATE AVAILABLE" text and "GET OLMOD" button
  only appear when that answer is newer than the running olmod. olcoop now throws that answer away, so they never appear.
  olmod still starts normally; "UNOFFICIAL MODIFIED VERSION" (olmod's normal label) still shows.
- The log notes it once: "[UPDATE] olmod reports olmod x on GitHub; olmod's update notice hidden".
- olcoop's own update notice (0.10.21) is unchanged.
- Code: UpdateCheck.cs UC4 prefix on olmod OlmodVersion.set_LatestKnownVersion forces null (not TryRefresh: skipping it would skip olmod Setup() and leave RunningVersion null).

## 0.10.23-alpha status (2026-12-25) - build-standalone, UNTESTED. Protocol 37.
User (0.10.22 test, screenshot): the between-levels LEAVE SESSION button is too large and overlaps the page-up hint and the upgrade list.
- Button scale 0.6 x 0.6 -> 0.45 wide x 0.5 tall, raised 45 units (UI_BOTTOM-150 -> UI_BOTTOM-195).
User also reported the load wait (pause) still not working on level 16. The 12-25 logs from both PCs show it ran: host held 15 s
(07:47:38-07:47:53) with its ship at speed 0.00 and the same position every second, banner drawn on every frame, robots 0 shots; the
joiner was held from 07:48:18 until it reported playing at 07:48:33 and was released 40 ms later. What the user saw that looked wrong
is not known yet - no change made to the load wait in this build.
- 0.10.22 test facts: olmod update notice hidden OK (log line seen); olcoop update check OK ("newest on GitHub v0.10.14-alpha - up to date"). Snapshot timing (joiner): 120/s host updates, gaps max 15-35 ms while flying; both PCs flat-screen at 120 Hz fixed (8.33 ms); host stood still most of the test so no strafing data.

## 0.10.24-alpha status (2026-12-25) - build-standalone, UNTESTED. Protocol 37.
User (clarifying the 0.10.22 report): the level's starting script (the opening comm message) must be held until all players have
loaded, so every player hears it.
- Found in the 12-25 host log: on level 16 the host ran the opening comm message and two robot reveals at 07:47:35, before its own
  loading screen ended and long before the joiner arrived (07:47:53).
- Now, when a joiner is connected, the host holds every level script that fires from level start until the load wait ends, then runs
  them in the same order, so the joiners get them live. Log: "host: level script ... held until all players have loaded" and
  "host: running N held level script(s) now (all players loaded)". If no one is still loading when the host starts playing, they
  run straight away; if the wait gives up after 120 s they run then.
- Includes 0.10.23 (smaller, higher LEAVE SESSION button).
- Code: WorldSync.cs W1 prefix -> LoadWait.DeferScript (host); LoadWait.RunDeferred replays via reflection ActivateScriptLink with s_replaying so W1 postfix broadcasts normally. Defer starts at StartLevel when a verified joiner is connected; ends on release, on "no one loading", or is dropped on DoneLevel.

## 0.10.25-alpha status (2026-12-25) - build-standalone, UNTESTED. Protocol 37.
User (12-25): the level 15 boss is still invisible and can't be destroyed by joined players.
What the 12-25 logs prove (host + joiner, 0.10.24):
- The joiner's copy of the boss (id 0, BOSS3) was created hidden (the boss starts hidden in the level) and stayed switched off the
  whole level: "active=False/False hidden=True renderers 0/28".
- During the fight the host did stream the boss: host "tx entries=93" per 5 s (one robot at 20/s) and the joiner received the same
  ("rx entries=93", unknownId=0), and robot 0's shots reached the joiner. But the joiner never logged "revealed id=0".
- That line is written every time the host's update says "revealed". So the host's updates never said "revealed": the host's boss
  was out and fighting while still carrying the game's "starts hidden" flag, and olcoop only marked a robot revealed by that flag.
  The joiner therefore kept its copy switched off: invisible, nothing to hit, but its shots (sent separately) still landed.
- 0.10.15's [BOSS] lines would have shown this, but they stopped after 300 lines - 20 minutes before the boss fight.
Fix:
- Host: a robot that is switched on at the host is sent as revealed, whatever its "starts hidden" flag says.
- Joiner: if the host says a robot is switched on and our copy is a hidden copy or a boss and is switched off, it is switched on
  (and logged: "joiner: robot id=0 BOSS3 (BOSS) is switched on at the host but was off here; switched on").
- [BOSS] lines now on both PCs: one when the boss changes state, then every 5 s while it is out; no 300-line cut-off.
- Code: Robots.cs Capture (F_REVEALED if active), ApplyFields else-branch force-on, BossWatch.Tick host+joiner, change-or-active logging, cap 3000.
- Not proven: WHY the host boss kept m_init_hidden while active (RevealRobot clears it; something else switched it on). The fix does not depend on it.

## 0.10.26-alpha status (2026-12-25) - build-standalone, UNTESTED. Protocol 37.
User: add a testing key to get to the boss quickly; severe frame-rate loss in some areas of level 15 (maybe effects from many
enemies); the joiner's ship still looks jittery.
- TESTING ONLY: host presses F9 during a level -> the host's ship goes to a free spot near the level's boss (facing it) and every
  joiner is placed next to the host. HUD says "TEST: WARPED TO THE BOSS"; log line "[TEST] F9 boss warp ...". If the boss fight
  hasn't started, fly into the arena. Does nothing for joiners or in levels without a boss.
- Frame rate (12-25 host log): the host's frame rate fell from ~250 to 70-100 fps at 08:26:50-08:27:15, during the heaviest fight of
  the level (robot updates sent doubled to ~1000 per 5 s, 72-115 robot shots per 5 s). That timing fits "many enemies", but what in
  the fight costs the frames (effects, robots, shots, lights) is NOT known. New "[PERF]" line every 5 s on every PC: average fps,
  worst single frame, active robots, live projectiles.
- Joiner jitter: new on the host, in the same [PERF] line, per joiner: control messages received per second and the shortest/
  longest gap between them (the host moves a joiner's ship from those). Uneven gaps would show the cause is on the network/input side.
- Includes 0.10.25's boss visibility fix.
- Code: TestTools.cs (TestBossWarp F9, PerfDiag; PD1 prefix Server.OnPlayerInputToServer; TT1 GameManager.Update). Remove/disable F9 before a public release.

## 0.10.27-alpha status (2026-12-25) - build-standalone, UNTESTED. Protocol 37.
User (0.10.26 test): F9 moved both players to the boss but the boss never appeared - its trigger hadn't fired. Both ships now look
smooth on the other PC.
- Host log: "F9 boss warp: host moved near BOSS3 (boss at (0, -1, 14), hidden=True) ... 1 joiner(s) moved", and no lockdown after it;
  the boss stayed "active=False hidden=True" on both PCs.
- F9 now also runs the level's own ScriptLockdownBoss (the script that started the 12-25 fight at 09:07:09: lockdown, boss revealed,
  boss bar). It goes through the normal script hook, so the joiners run it too. Log: "[TEST] F9 boss warp: ran ... (starts the boss
  fight)"; HUD "TEST: WARPED TO THE BOSS - FIGHT STARTED".
- [PERF] in the 0.10.26 test: host steady ~240-260 fps; the joiner's controls arrived at an even 120/s with gaps up to 24 ms (one
  173 ms gap at level start). Smooth ships were reported for this session; nothing was changed for that.

## 0.10.28-alpha status (2026-12-25) - build-standalone, UNTESTED. Protocol 37.
User (0.10.27 test): the level 15 boss is now visible and destroyable for the joiner (0.10.25 fix confirmed: joiner "revealed id=0 (BOSS
BOSS3)", "[BOSS] joiner: ... active=True hidden=False renderers 28/28", boss killed by the joiner). Frame rate is very bad in battles.
- The [PERF] "projectiles" figure in 0.10.26/0.10.27 was wrong: ProjectileManager.proj_list is a reuse pool (FindNextProj reuses
  entries whose m_alive is false), so it only grew (0 -> 161) and never showed live shots. Now: "live projectiles N (pool M)".
- What the 0.10.27 logs do show: host fps 240-270 until the boss area's robots woke (09:48:44, 5 -> 14 active), then 145-165 with
  0-6 pool entries; 85-150 in the fight. Joiner 250 -> 160-190 when the fight started, 75-98 near the end. Cause still unproven.
- Joiner unity.log: "host id {0} has been already deleted" 6 times a second for the whole session (1157 lines), not tied to the
  fight. Not investigated yet.
- F9 test warp + ScriptLockdownBoss worked as intended (fight started).

## 0.10.29-alpha status (2026-12-25) - build-standalone, UNTESTED. Protocol 37.
User: co-op battles have heavy stutters ("moments of no frames"); average fps is misleading. A host-alone run of the level 15 boss
fight (0.10.28 log 10:04:47) was "pretty much perfectly smooth" except a moment when the boss died (log: two 139 ms frames, at the
F9 arena start and at the boss's death; every other 5 s window's worst frame 8-33 ms). With a joiner: host 252/148/130 ms, joiner
156-228 ms. Cause unproven.
- [HITCH] (every PC, co-op PLAYING, cap 1000): each frame over 50 ms logs its length; whether the garbage collector ran since the
  previous frame; how many olcoop log lines were written (and the busiest tag); robots added/died; active robots; live projectiles.
- Why log lines are counted: every olcoop line is a disk write (AutoFlush) plus a Unity Debug.Log; the joiner logs hundreds of
  [DMG] lines a second in the boss fight.

## 0.10.30-alpha status (2026-12-25) - build-standalone, UNTESTED. Protocol 37.
User (0.10.29 test): stutters "much better". Audio stutters on the host, not every time, when the host fires a time bomb.
- 0.10.29 [HITCH]: no garbage collection and 0-1 olcoop log lines in any frozen frame (the joiner logged ~600 [DMG] lines in 5 s
  with no freeze), so neither is the cause. Both PCs froze at the same moments (joiner clock ~40.4 s ahead): host 10:23:57.7-57.9 /
  joiner 10:24:38.2-38.6, and host 10:24:21.5-22.0 / joiner 10:25:02.2-02.4 - the second in the frame N20 cancelled a time bomb's
  slow motion (0.59 -> 1). Unproven as the cause.
- Game code (GameplayManager.Update IL): when SLOW_MO_TIMER runs out the game plays a sound and eases SLOW_MO_AMOUNT back to 1
  (+0.5/s while the timer is above -1, then +2/s). N20 (0.7.13, meant for the weapon wheel) snapped it to 1 in one frame instead.
- N20 now only cancels the weapon wheel's slow motion (WheelSelectActive); a time bomb's slow motion ends the stock way on each PC.
- [HITCH] lines add timeScale and the slow-motion amount/timer.

## 0.10.31-alpha status (2026-12-25) - build-standalone, UNTESTED. Protocol 37.
User: the weapon wheel slow motion should not be in place during co-op sessions.
- Game code: GameplayManager.Update reads WheelSelectActive once, only to choose the wheel's 0.16667 slow motion; that branch also
  skips the time bomb's SLOW_MO_TIMER countdown. 0.7.13-0.10.30 undid the wheel slow motion after the fact (0.10.29 and older also
  snapped a time bomb's ease-back to full speed; 0.10.30 skipped the cancel while a time bomb timer ran, so the wheel could still
  slow the game during a time bomb).
- N20 now hides WheelSelectActive from that one read (prefix clears it, postfix restores it): the wheel never slows the game in
  co-op, and a time bomb's slow motion counts down and eases back the stock way, wheel open or not. Log: "[NET] co-op: weapon wheel
  open - its slow motion is off in co-op" (first 5).
- Keeps 0.10.30's [HITCH] timeScale/slow-motion fields.

## 0.10.32-alpha status (2026-12-25) - build-standalone, UNTESTED. Protocol 37.
User: check the 11:00 session (0.10.31, level 15, F9 boss fight, team wipe and restart) thoroughly for a public release candidate.
- Host "[ERROR] steam server receive: KeyNotFoundException" each time a joiner's loadout arrived (11:03:17, 11:09:12), thrown by
  olmod's MPTweaksOnLoadoutDataMessage.Postfix -> ClientModifiersValid (m_player_loadout_data[conn] with no entry). That postfix is
  online-lobby validation (can disconnect the sender) and the exception stopped UNET reading the rest of that packet. N24 skips it
  in co-op. Log: "[NET] co-op: skipped olmod's online-lobby loadout check".
- F9 boss warp disabled (TestBossWarp.Enabled = false) for the public release; the code stays for testing.
- Confirmed in the logs: 0.10.31 time bomb slow motion now eases back (timeScale 0.56, slow-mo 0.57/0.0 one dump after the timer
  ran out); boss visible/damageable for the joiner; team wipe restart reloads both PCs. The weapon wheel was not opened (no log).
- Still open (not fixed): freezes of 100-217 ms on both PCs at the same moments, no GC/logging/slow motion involved, near ship
  deaths; joiner kill counter 1 behind the host's after a robot died while hidden on the joiner (id=14, visible=False); UNET
  "host id" warnings ~4/s in both unity.logs; olmod ship smoothing NullReferenceException once per joiner spawn (suppressed).

## 0.10.33-alpha status (2026-12-25) - build-standalone, UNTESTED. Protocol 37.
User (0.10.32 test): entering level 15 the opening script did not wait for the other player.
- 11:19 host log, 2nd session: host level start 11:21:05.643, joiner's connection verified 05.742, opening script (ScriptCommMessage
  24) ran unheld at 05.875; the load wait itself then held ships correctly (08.924-09.862). Since 0.10.24 the decision to hold
  scripts was made once at level start, and the joiner connected 0.1 s too late to count. Not caused by 0.10.32's changes.
- The host now holds level scripts from every level start; the first PLAYING tick starts the load wait if anyone is still loading
  (scripts run when they're in) or runs them at once if no one is.
- 1st session (11:20): the joiner connected after the host's level was already running (join in progress); the opening script
  had already played. Unchanged.

## 0.11.0-alpha status (2026-12-25) - PUBLIC RELEASE build. Protocol 37.
- 0.10.33 (user-tested) with test-only diagnostics removed: TestTools.cs (F9 warp, [PERF], [HITCH]), ShipDiag.cs ([SMOOTH]), BossWatch periodic [BOSS] log (boss keep-on kept), CoopLog line counters. 358 patches.
- Still open: freezes near ship deaths/explosions; joiner kill counter 1 behind after a hidden-robot kill; UNET "host id" warnings ~4/s.
