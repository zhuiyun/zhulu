# Repack the existing environment assets for the painted material.
# Geometry, vertex streams, indices, transforms and the original artwork are untouched.
# Only the material references change. External JPEGs go through Unity's mobile
# TextureImporter instead of shipping all three 2048px embedded PBR maps as RGBA.
function Export-ZhuluScenery([string]$Source, [string]$Destination) {
    $bytes = [IO.File]::ReadAllBytes($Source)
    $length = [BitConverter]::ToInt32($bytes, 12)
    $header = [Text.Encoding]::UTF8.GetString($bytes,20,$length)
    $data = [System.Text.Json.Nodes.JsonNode]::Parse($header)
    $material = $data['materials'][0]
    $pbr = $material['pbrMetallicRoughness']
    $image = $data['images'][0]
    if ($data['materials'].Count -ne 1 -or $data['images'].Count -ne 3 -or
        $image['mimeType'].ToString() -ne 'image/jpeg' -or
        $pbr['baseColorTexture']['index'].ToString() -ne '0' -or
        $data['textures'][0]['source'].ToString() -ne '0') {
        # Allow a hand-authored replacement with a different material layout.
        Copy-Item -LiteralPath $Source -Destination $Destination -Force
        return
    }
    $view = $data['bufferViews'][[int]($image['bufferView'].ToString())]
    $offset = $length + 28 + [int]($view['byteOffset'].ToString())
    $size = [int]($view['byteLength'].ToString())
    if ($offset + $size -gt $bytes.Length -or $bytes[$offset] -ne 255 -or $bytes[$offset+1] -ne 216) {
        throw "Invalid base color in $Source"
    }
    $name = [IO.Path]::GetFileNameWithoutExtension($Source) + '-paint.jpg'
    $jpeg = [byte[]]::new($size)
    [Buffer]::BlockCopy($bytes, $offset, $jpeg, 0, $size)
    [IO.File]::WriteAllBytes((Join-Path (Split-Path $Destination -Parent) $name),$jpeg)

    $null = $material.AsObject().Remove('normalTexture')
    $null = $pbr.AsObject().Remove('metallicRoughnessTexture')
    $pbr['metallicFactor'] = [System.Text.Json.Nodes.JsonNode]::Parse('0')
    $data['textures'] = [System.Text.Json.Nodes.JsonNode]::Parse('[{"source":0}]')
    $data['images'] = [System.Text.Json.Nodes.JsonNode]::Parse('[{"uri":"' + $name + '"}]')
    $json = $data.ToJsonString()
    $padded = $json + (' ' * ((4 - [Text.Encoding]::UTF8.GetByteCount($json) % 4) % 4))
    $newHeader = [Text.Encoding]::UTF8.GetBytes($padded)
    $file = [IO.BinaryWriter]::new([IO.File]::Create($Destination))
    try {
        $file.Write($bytes,0,8)
        $file.Write([int]($bytes.Length - $length + $newHeader.Length))
        $file.Write([int]$newHeader.Length)
        $file.Write($bytes,16,4)
        $file.Write($newHeader)
        $file.Write($bytes,20+$length,$bytes.Length-20-$length)
    } finally { $file.Dispose() }
}
