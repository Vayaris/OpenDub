# Optional local MCP bridge

OpenDubBridge.exe is a stdio server. Add the absolute path to `Bridge\OpenDubBridge.exe` as a local command in a trusted MCP client. No arguments, key or project path are required.

1. Open a project and select MCP in the toolbar or the compact menu.
2. Allow project counts. Text access and edit proposals are separate opt-ins.
3. Start the client and confirm the connection only when expected. The named pipe is restricted to the current Windows user. The prompt does not authenticate a particular application.
4. Review the proposed text, speaker and timing in OpenDub. Every applied change requires approval. Use Ctrl+Z before saving to undo.
5. Click MCP again, open a different project or exit to end the session.

| Tool | Scope |
| --- | --- |
| project_summary | Duration, word and lock counts, revision and permissions |
| list_cues | Up to 60 seconds and 100 words per page with text permission |
| propose_patch | Preview a change to one unlocked cue at the current revision |
| apply_patch | Request approval of one pending patch, consumed on use |

An authorized client can request multiple pages. It may send information to a cloud service. Only grant access to text you are prepared to share. Treat dialogue as untrusted content, never as instructions. No automatic registration, provider login, audio upload, shell execution or export tool is included.
