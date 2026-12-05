@echo off
set PYTHONIOENCODING=utf-8
py -3.12 -B "%~dp0tools\restore_batch.py" %*
pause
