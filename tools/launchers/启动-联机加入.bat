@echo off
rem Link JOIN to 127.0.0.1:12345 (use the host LAN IP for LAN play). Optional: drop a .gba here.
start "" "%~dp0..\..\RetroTool.exe" %* --link-join 127.0.0.1:12345

