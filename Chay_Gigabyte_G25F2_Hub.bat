@echo off
powershell -NoProfile -WindowStyle Hidden -Command "try { Start-Process -FilePath '%~dp0GigabyteG25F2Hub.exe' -WorkingDirectory '%~dp0' -Verb RunAs } catch { Start-Process -FilePath '%~dp0GigabyteG25F2Hub.exe' -WorkingDirectory '%~dp0' }"
