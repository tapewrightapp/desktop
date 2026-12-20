# Gets the optional upscaler: ONNX Runtime (MIT) and the Real-ESRGAN general x4v3 model (BSD-3-Clause), about 18 MB.
# Every file is checked against a known checksum. Needs Python. Use: pwsh tools/get-upscaler.ps1
$ErrorActionPreference = 'Stop'
$root = Resolve-Path "$PSScriptRoot/.."
$cache = "$root/.local/ai"
$out = "$root/.local/upscaler"
New-Item -ItemType Directory -Force $cache, $out | Out-Null
$files = @(
    @('realesr-general-x4v3.pth', 'https://github.com/xinntao/Real-ESRGAN/releases/download/v0.2.5.0/realesr-general-x4v3.pth', '8dc7edb9ac80ccdc30c3a5dca6616509367f05fbc184ad95b731f05bece96292'),
    @('ort.zip', 'https://api.nuget.org/v3-flatcontainer/microsoft.ml.onnxruntime.directml/1.24.4/microsoft.ml.onnxruntime.directml.1.24.4.nupkg', '57e9f11b73437bef7a309496135d4c1f96b1a8e9ddba60013fa27bfc1d788681')
)
foreach ($file in $files) {
    $path = Join-Path $cache $file[0]
    if (-not (Test-Path $path)) { Invoke-WebRequest $file[1] -OutFile $path }
    if ((Get-FileHash $path -Algorithm SHA256).Hash -ne $file[2]) { throw "$path is not the expected file" }
}
Expand-Archive "$cache/ort.zip" "$cache/ort" -Force
Copy-Item "$cache/ort/runtimes/win-x64/native/onnxruntime.dll" $out
Copy-Item "$cache/ort/LICENSE" "$out/onnxruntime-license.txt"
Copy-Item "$cache/ort/ThirdPartyNotices.txt" "$out/onnxruntime-notices.txt"
Invoke-WebRequest 'https://raw.githubusercontent.com/xinntao/Real-ESRGAN/v0.2.5.0/LICENSE' -OutFile "$out/upscaler-license.txt"
python -I "$root/tools/build-ai-model.py" "$cache/realesr-general-x4v3.pth" "$out/upscaler.onnx"
if ($LASTEXITCODE) { throw 'The model could not be made' }
Get-ChildItem $out | ForEach-Object { "{0}  {1:N1} MB" -f $_.Name, ($_.Length / 1MB) }
