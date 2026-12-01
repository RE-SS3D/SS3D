@echo off
rem Starts the UI bible's server and opens the page, so its "Download required SS13 assets" button works.
rem Close this window to stop the server.
cd /d "%~dp0"
where python >nul 2>nul
if %errorlevel%==0 (python serve.py --open) else (py serve.py --open)
if errorlevel 1 pause
