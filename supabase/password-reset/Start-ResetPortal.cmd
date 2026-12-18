@echo off
setlocal
where node.exe >nul 2>&1
if errorlevel 1 (
    "%USERPROFILE%\.cache\codex-runtimes\codex-primary-runtime\dependencies\node\bin\node.exe" "%~dp0serve-local.mjs"
) else (
    node.exe "%~dp0serve-local.mjs"
)
if errorlevel 1 pause
