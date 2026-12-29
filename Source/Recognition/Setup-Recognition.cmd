@echo off
setlocal EnableExtensions DisableDelayedExpansion
cd /d "%~dp0" || goto failed
set "ROOT=%LOCALAPPDATA%\BinderWisp Public\Recognition"
set "PY=%LOCALAPPDATA%\Programs\Python\Python311\python.exe"
if exist "%PY%" goto pythonready
for /f "delims=" %%P in ('py -3.11 -c "import sys; print(sys.executable)" 2^>nul') do set "PY=%%P"
if exist "%PY%" goto pythonready
echo Installing Python 3.11 for this Windows account...
winget install --id Python.Python.3.11 --exact --source winget --scope user --accept-package-agreements --accept-source-agreements
if not exist "%PY%" goto failed
:pythonready
set "TESS=%ProgramFiles%\Tesseract-OCR\tesseract.exe"
if exist "%TESS%" goto tessready
for /f "delims=" %%T in ('where tesseract.exe 2^>nul') do set "TESS=%%T"
if exist "%TESS%" goto tessready
echo Installing Tesseract OCR...
winget install --id UB-Mannheim.TesseractOCR --exact --source winget --accept-package-agreements --accept-source-agreements
if not exist "%TESS%" goto failed
:tessready
"%PY%" -c "import struct,sys; assert sys.version_info[:2]==(3,11) and struct.calcsize('P')==8" || goto failed
"%PY%" -m venv "%ROOT%\venv" || goto failed
set "RUN=%ROOT%\venv\Scripts\python.exe"
"%RUN%" -m pip install "numpy<2" opencv-contrib-python==4.10.0.84 paddlepaddle==2.6.2 paddleocr==2.8.1 pytesseract onnxruntime usearch || goto failed
"%RUN%" -c "from pathlib import Path; import os; (Path(os.environ['ROOT'])/'tesseract-path.txt').write_text(os.environ['TESS'], encoding='utf-8')" || goto failed
"%RUN%" "%~dp0prepare.py" || goto failed
>"%ROOT%\ready" echo 1
echo BinderWisp local recognition is ready.
pause
exit /b 0
:failed
echo Setup could not finish. See the error above.
pause
exit /b 1
