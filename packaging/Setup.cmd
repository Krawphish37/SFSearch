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

rem The settings as a complete file, for agents that take a file or pasted lines.
set "F=%H%\sfsearch.mcp.json"
> "%F%" echo {
>> "%F%" echo   "mcpServers": {
>> "%F%" echo     "sfsearch": {
>> "%F%" echo       "command": "%J%\\bin\\SFSearch.Mcp.exe",
>> "%F%" echo       "args": ["--home", "%J%"]
>> "%F%" echo     }
>> "%F%" echo   }
>> "%F%" echo }

rem Claude Code: its command-line program if that is installed; else the copy the Claude desktop app keeps for its
rem Code tab, which is not on the PATH. Both keep their MCP servers in the same place.
set "CLAUDE="
set "APP=Claude Code"
for /f "delims=" %%F in ('where claude 2^>nul') do if not defined CLAUDE set "CLAUDE=%%F"
if defined CLAUDE goto :register
set "APP=the Claude desktop app"
for %%R in ("%LOCALAPPDATA%\Claude-Data" "%APPDATA%\Claude" "%LOCALAPPDATA%\Claude" "%LOCALAPPDATA%\AnthropicClaude") do call :look "%%~R"
if defined CLAUDE goto :register

echo Claude Code wasn't found on this PC, so nothing was registered.
echo.
echo If you use the Claude desktop app: open its Code tab once, so the app sets up Claude Code, then run
echo Setup.cmd again. If it still isn't found, "Connect your agent" in README.md has two other ways.
goto :json

:register
echo Registering SFSearch with %APP% for all your projects...
if not "%APP%"=="Claude Code" echo   with: %CLAUDE%
call "%CLAUDE%" mcp remove sfsearch --scope user >nul 2>nul
call "%CLAUDE%" mcp add sfsearch --scope user -- "%H%\bin\SFSearch.Mcp.exe" --home "%H%"
if errorlevel 1 goto :failed
echo.
if "%APP%"=="Claude Code" goto :donecli
echo Done. In the Claude desktop app, start a new session in the Code tab and ask it something like
echo "what is 000CF2 in Starfield.esm?". If it has no SFSearch tools, quit the app completely and open it again.
goto :json
:donecli
echo Done. Start a new Claude Code session and approve the "sfsearch" server when it asks. The Claude desktop
echo app's Code tab uses the same registration.
goto :json
:failed
echo That didn't work. Use the settings below instead.

:json
echo.
echo For any other agent (Codex, Gemini CLI, Cursor, LM Studio, the Claude desktop app's Chat tab ...), add this
echo server to its MCP settings:
echo.
echo   "sfsearch": {
echo     "command": "%J%\\bin\\SFSearch.Mcp.exe",
echo     "args": ["--home", "%J%"]
echo   }
echo.
echo Most agents keep these under "mcpServers"; VS Code uses "servers". The complete file is saved here as
echo sfsearch.mcp.json. README.md has the details.
goto :end

:look
rem %1: a folder the Claude desktop app may keep Claude Code under (a claude-code folder with a folder for each version).
rem Only a claude.exe below a claude-code folder counts: the desktop app itself is a claude.exe too.
if not exist "%~1\" goto :eof
for /f "delims=" %%F in ('dir /b /s /a-d "%~1\claude.exe" 2^>nul ^| findstr /i /c:"claude-code"') do set "CLAUDE=%%F"
goto :eof

:end
echo.
pause
