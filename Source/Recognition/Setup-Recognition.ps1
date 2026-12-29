param([string]$Python)
$ErrorActionPreference='Stop'
$root=Join-Path $env:LOCALAPPDATA 'BinderWisp Public\Recognition'
New-Item -ItemType Directory -Force $root | Out-Null
function Invoke-Checked([string]$program,[string[]]$arguments) {
    & $program @arguments
    if ($LASTEXITCODE -ne 0) { throw "$program failed ($LASTEXITCODE)." }
}
if (!$Python) {
    $launcher=Get-Command py -ErrorAction SilentlyContinue
    if ($launcher) { $Python=& $launcher.Source -3.11 -c 'import sys; print(sys.executable)' }
    if (!$Python) { $Python=Join-Path $env:LOCALAPPDATA 'Programs\Python\Python311\python.exe' }
}
if (!(Test-Path -LiteralPath $Python)) { throw 'Install 64-bit Python 3.11 with the Python launcher, then run setup again.' }
$tesseract=(Get-Command tesseract.exe -ErrorAction SilentlyContinue).Source
if (!$tesseract) { $tesseract=Join-Path $env:ProgramFiles 'Tesseract-OCR\tesseract.exe' }
if (!(Test-Path -LiteralPath $tesseract)) { throw 'Install Tesseract OCR with English language data, then run setup again.' }
Invoke-Checked $Python @('-c','import struct,sys; assert sys.version_info[:2]==(3,11) and struct.calcsize("P")==8')
Invoke-Checked $Python @('-m','venv',(Join-Path $root 'venv'))
$runtime=Join-Path $root 'venv\Scripts\python.exe'
Invoke-Checked $runtime @('-m','pip','install','numpy<2','opencv-contrib-python==4.10.0.84','paddlepaddle==2.6.2','paddleocr==2.8.1','pytesseract','onnxruntime','usearch')
$tesseract | Set-Content -Encoding UTF8 (Join-Path $root 'tesseract-path.txt')
Invoke-Checked $runtime @((Join-Path $PSScriptRoot 'prepare.py'))
Set-Content (Join-Path $root 'ready') '1'
Write-Host 'Local recognition is ready. Open Review matches or scan a card.'
