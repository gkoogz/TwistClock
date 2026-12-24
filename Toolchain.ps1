# Use Visual Studio's registered installation, including standalone Build Tools.
$finder=Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio\Installer\vswhere.exe'
if(!(Test-Path -LiteralPath $finder)){throw 'Install Visual Studio Build Tools with Desktop development with C++.'}
$vsRoot=& $finder -latest -products '*' -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath
if(!$vsRoot){throw 'Visual Studio x64 C++ tools not found.'}
$compiler=Join-Path $vsRoot 'MSBuild\Current\Bin\Roslyn\csc.exe'
if(!(Test-Path -LiteralPath $compiler)){throw 'Install the Visual Studio Roslyn C# compiler.'}
