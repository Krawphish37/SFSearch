@echo off
setlocal
rem Connects SFSearch to your AI agent. Run it again after moving this folder.
set "H=%~dp0"
set "H=%H:~0,-1%"
set "J=%H:\=\\%"
echo SFSearch is in: %H%
echo.
"%H%\bin\SFSearch.exe" Version
if errorlevel 1 (
  echo SFSearch didn't start. If Windows blocked it, see "Windows warnings" in README.md.
  goto :end
)
echo.
where claude >nul 2>nul
if errorlevel 1 (
  echo Claude Code wasn't found on this PC, so nothing was registered.
  goto :json
)
echo Registering SFSearch with Claude Code for all your projects...
call claude mcp remove sfsearch --scope user >nul 2>nul
call claude mcp add sfsearch --scope user -- "%H%\bin\SFSearch.Mcp.exe" --home "%H%"
if errorlevel 1 (
  echo That didn't work. Use the settings below instead.
  goto :json
)
echo Done. Start a new Claude Code session and approve the "sfsearch" server when it asks.
echo.
:json
echo For another agent (Codex, Gemini CLI, Cursor, LM Studio, Claude Desktop ...), add this server to its MCP settings:
echo.
echo   "sfsearch": {
echo     "command": "%J%\\bin\\SFSearch.Mcp.exe",
echo     "args": ["--home", "%J%"]
echo   }
echo.
echo Most agents keep these under "mcpServers"; VS Code uses "servers". README.md has the details.
:end
echo.
pause
