@echo off
cd /d "C:\Program Files (x86)\Steam\steamapps\common\Deadlock\game\bin\win64"
.\deadworks.exe -dedicated -console -dev -insecure -allow_no_lobby_connect ^
  +tv_citadel_auto_record 0 +spec_replay_enable 0 +tv_enable 0 ^
  +citadel_upload_replay_enabled 0 ^
  +hostport 27067 ^
  +map dl_midtown
