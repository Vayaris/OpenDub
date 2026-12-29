# Live Dub and role exchange

Open **Live Dub** from the editor or the compact toolbar menu. Rehearsal and recording work differently. A host can start or pause playback on one guest's editor. Each actor chooses when to record locally. Nothing in the protocol starts a microphone, records a Discord call or sends a recording.

## Rehearse on two PCs

1. Save a project and give your partner a copy using a channel you trust. Both people must open the same saved project or its role copy. Starting separate new projects from the same video creates different project IDs.
2. Open **Live Dub** and choose your role on each PC. Keep Discord open separately if you want to speak to one another.
3. On the host, select the private IPv4 address of the trusted local network. **This PC only** is the default and only allows a second instance on the same PC. Choose **Host session**, confirm, then copy the entire private invitation with Ctrl+C. Send it only to your guest. Anyone holding it can attempt to use the one available guest slot.
4. The guest pastes the invitation in the text field below the address selector, clicks **Join by invitation** and confirms remote playback control. The address selector is for hosting only.
5. The host can seek in the editor and click **Pause / align** to put both playheads at that position. **Start · 3 s** schedules both players to begin after a shared countdown at normal speed. Use the Live Dub buttons for shared commands. The regular editor controls remain local.
6. Choose **Leave** or close Live Dub to disconnect. To reconnect, create a fresh invitation and repeat the join process.

A host invitation expires after ten minutes or one connection attempt. If the pairing fails, verify the project and video, check the selected network and create another invitation. Some private networks isolate devices or restrict incoming connections. OpenDub does not change firewall or router settings. Do not expose a session to the public internet.

**Experimental limits.** This is a two-person rehearsal tool for a trusted private network. It does not include a relay service or synchronized remote microphone activation. Pairing uses a one-session TLS certificate with a fingerprint and secret in the invitation. OpenDub checks the project ID and video hash, estimates clock offset from five round trips, then sends timing and role IDs. It does not compensate continuously for drift, decoder delay, audio interfaces or buffering. Use **Pause / align** between scenes. Opening another project or returning to Projects ends the session.

## Record and exchange files

1. Select the role and choose **Role project**. Review the disclosure before creating a new .odub file. It includes the **full video with its original sound**, plus this role's words and timings. Other roles' scripts, actor assignments, separate audio tracks and microphone takes are excluded. Do not share the file unless you have permission to share the complete source. If only a short scene can be shared, make a project from that authorized clip first.
2. The actor opens the role project, selects a line and uses **Studio** to record. **Local studio** in Live Dub selects the current or next line of the chosen role. If Studio is already open on a guest, a host start signal cues the selected line locally when idle. Active capture ignores remote controls. Save the project to keep local takes.
3. Leave any active session. Choose **Package takes** and check only the WAVs to share. The .odtakes archive includes those WAVs, cue identifiers and timing data. It does not contain the source video. The current limit is 100 takes and 1 GiB per package, with a 256 MiB maximum per WAV. Takes must be linked to lines.
4. Send that archive manually. In the original project, choose **Import** and review the report before adding takes. A later save with unchanged lines is allowed. Wrong projects or video hashes are rejected. Duplicates are ignored. If a line's words or timing changed, the return is skipped for safety. Supply an updated role copy for another take or explicitly realign the WAV in Studio.
5. Choose the desired variants in Studio and **save the project**. Import does not overwrite existing choices.

Role packages and returns are ordinary local files. They are not encrypted by OpenDub. Only exchange them with trusted collaborators.

## Checks for contributors

Run `dotnet run --project checks/Live` at the repository root with .NET 10. The executable exercises loopback pairing, delay and reconnection, wrong credentials and media, a role project round trip, alternate WAVs, duplicate detection and revision conflicts. It does not measure audiovisual drift across physical PCs.
