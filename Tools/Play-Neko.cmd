@echo off
setlocal
where node.exe >nul 2>&1
if errorlevel 1 (
  echo Node.js is required to run the local preview.
  pause
  exit /b 1
)
node "%~dp0Preview-NekoWeb.cjs" --open
if errorlevel 1 pause
