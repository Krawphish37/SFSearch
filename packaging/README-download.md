## The download: start here
This folder runs as it is. You need Windows 10 or 11 and Starfield; there is nothing to install or build (.NET and SQLite are inside `bin\`).

1. **Unpack the whole folder somewhere permanent,** for example `C:\Modding\SFSearch` (avoid `Program Files`). Keep its files together: `sfsearch.home` marks the folder where SFSearch keeps its settings and indexes.
2. **Run `Setup.cmd`.** It checks that SFSearch starts, registers it with Claude Code if you have it, and prints the settings for any other agent.
3. **Start a new agent session,** approve the `sfsearch` server if asked, and ask something like "what is 000CF2 in Starfield.esm?".

**If Windows warns you.** SFSearch isn't signed, so Windows may say "Windows protected your PC" when you run `Setup.cmd`: choose **More info**, then **Run anyway**. To avoid the warning, right-click the downloaded zip before unpacking, choose **Properties**, tick **Unblock** and press OK. Microsoft Defender may also show "Security scan required" the first time SFSearch runs: it is checking a program it hasn't seen before, which takes about 10 seconds, and SFSearch starts when the scan is done.

**Starfield** is found by itself for Steam and Xbox (Game Pass) installs; only Steam has been tested. Any other location: `sfs.cmd SetData "<path to Data>"`.

**Disk space:** about 150 MB for this folder, about 1 GB of indexes that stay, and 1 to 2 GB of working files that come and go (see "What is on disk").

**Champollion is included.** The `scripts` report decompiles Papyrus scripts with [Champollion](https://github.com/Orvid/Champollion) 1.3.2, the unchanged official release, in `tools\champollion\`. It is a separate program under the LGPL-3.0 (`licenses\Champollion.LGPL-3.0.txt`). To use another copy, set its path in `sfsearch.json`.

## Connect your agent
`Setup.cmd` does this for Claude Code and prints the lines for other agents. By hand, with `<folder>` being this folder:

**Claude Code**, for every project:
```powershell
claude mcp add sfsearch --scope user -- "<folder>\bin\SFSearch.Mcp.exe" --home "<folder>"
```

**Other agents that run local MCP servers** (Codex, Gemini CLI, Cursor, LM Studio, Claude Desktop and others): add this server to the agent's MCP settings. Most keep servers under `"mcpServers"`; VS Code uses `"servers"`; Codex uses a TOML file with the same command and arguments.
```json
{
  "mcpServers": {
    "sfsearch": {
      "command": "<folder>\\bin\\SFSearch.Mcp.exe",
      "args": ["--home", "<folder>"]
    }
  }
}
```
(In JSON, write each `\` of the path twice.)

**Agents without MCP** can run `sfs.cmd <verb> ...` in this folder (`sfs.cmd find 000CF2`, `sfs.cmd Version`).

**Give your agent the guide:** `AGENTS.md`, and `agent-docs\skills\sfsearch\SKILL.md` (which tool answers which question, and how to read an answer). For Claude Code, copy the `agent-docs\skills\sfsearch` folder into your project's `.claude\skills\` folder.

SFSearch has been tested with Claude. Other agents use the same tools; how well a model does with them hasn't been measured yet.

## Updating
Stop the service (`sfs.cmd Service stop`) and close your agent sessions, then unpack the new version over this folder. Your settings, stored queries, add-ons and indexes stay.

## The source
This download has no source code. SFSearch's is at https://github.com/Krawphish37/SFSearch (the tag of this version), and its Mutagen build's at the branches named in "About the Mutagen build" below. Building from source, changing SFSearch and making add-ons are described there.
