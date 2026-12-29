# Builds FloatNotes.exe with the C# compiler that ships with Windows.
#   build.ps1 -Test <folder>   builds the self test into <folder> instead
param([string]$Test)
$csc = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe'
Push-Location $PSScriptRoot
$opts = '/nologo', '/target:winexe', '/codepage:65001', '/win32icon:app.ico', '/r:Microsoft.VisualBasic.dll'
if ($Test) { & $csc $opts /main:SelfTest "/out:$Test\SelfTest.exe" FloatNotes.cs test\SelfTest.cs }
else { & $csc $opts /main:FloatNotes /out:FloatNotes.exe FloatNotes.cs }
$code = $LASTEXITCODE
Pop-Location
exit $code
