@echo off
rem Experimental NDS WFC profile 1 (independent WFC ID/MAC/save). Default DNS: Kaeru.
rem Drag a .nds ROM onto this file, or start it and open a ROM from RetroTool.
start "" "%~dp0RetroTool_WFC.exe" --wfc-profile wfc1 --wfc-dns kaeru %*
