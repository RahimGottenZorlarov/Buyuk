# Duello - Poly Haven (CC0) asset indirici
# Kullanim: powershell -ExecutionPolicy Bypass -File Tools\download_assets.ps1
$ErrorActionPreference = 'Continue'
$ProgressPreference = 'SilentlyContinue'
$root = Split-Path -Parent $PSScriptRoot
$dst  = Join-Path $root 'Assets\ThirdParty\PolyHaven'
New-Item -ItemType Directory -Force -Path $dst | Out-Null

function Get-File($url, $path) {
    if (Test-Path $path) { return }
    New-Item -ItemType Directory -Force -Path (Split-Path $path) | Out-Null
    for ($i = 0; $i -lt 3; $i++) {
        try { Invoke-WebRequest $url -OutFile $path -UseBasicParsing; return } catch { Start-Sleep 2 }
    }
    Write-Warning "Indirilemedi: $url"
}

# ---------- Modeller (FBX 1k) ----------
$models = @(
 'fir_sapling','fir_sapling_medium','island_tree_02','dead_tree_trunk','dead_tree_trunk_02','tree_stump_01','tree_stump_02',
 'boulder_01','rock_moss_set_01','rock_moss_set_02','rock_face_01','rock_07','rock_09','stone_01',
 'fern_02','grass_medium_01','grass_medium_02','shrub_02','shrub_04','moss_01','dry_branches_medium_01',
 'wooden_crate_01','wine_barrel_01','Barrel_01','wooden_bucket_01','stone_fire_pit','large_castle_door','wooden_lantern_01',
 'kite_shield','ornate_medieval_mace','antique_katana_01','wooden_handle_saber','wooden_axe','ornate_medieval_dagger'
)
foreach ($id in $models) {
    Write-Host "Model: $id"
    $f = Invoke-RestMethod "https://api.polyhaven.com/files/$id"
    $x = $f.fbx.'1k'.fbx
    if (-not $x) { Write-Warning "fbx yok: $id"; continue }
    $dir = Join-Path $dst "Models\$id"
    Get-File $x.url (Join-Path $dir "$id.fbx")
    foreach ($p in $x.include.PSObject.Properties) {
        Get-File $p.Value.url (Join-Path $dir $p.Name)
    }
}

# ---------- Agac dokulari (prosedurel agaclar icin) ----------
$f = Invoke-RestMethod "https://api.polyhaven.com/files/pine_tree_01"
$dir = Join-Path $dst 'Trees\pine'
foreach ($p in $f.fbx.'1k'.fbx.include.PSObject.Properties) {
    if ($p.Name -match 'twig|trunk_a|bark') { Get-File $p.Value.url (Join-Path $dir (Split-Path $p.Name -Leaf)) }
}

# ---------- Zemin / yapi dokulari (2k) ----------
$textures = @(
 'leafy_grass','forrest_ground_01','aerial_rocks_02','brown_mud_leaves_01','dry_decay_leaves',
 'castle_brick_07','medieval_blocks_02','mossy_stone_wall','medieval_wood','reed_roof_04','cobblestone_floor_01','rock_face'
)
foreach ($id in $textures) {
    Write-Host "Doku: $id"
    try { $f = Invoke-RestMethod "https://api.polyhaven.com/files/$id" } catch { Write-Warning "yok: $id"; continue }
    $dir = Join-Path $dst "Textures\$id"
    foreach ($map in 'Diffuse','nor_gl','Rough','AO') {
        $m = $f.$map
        if ($m) { Get-File $m.'2k'.jpg.url (Join-Path $dir "${id}_$map.jpg") }
    }
}

# ---------- Gokyuzu HDRI ----------
$hdris = @('kloofendal_48d_partly_cloudy_puresky','kloofendal_43d_clear_puresky','qwantani_puresky')
foreach ($id in $hdris) {
    try { $f = Invoke-RestMethod "https://api.polyhaven.com/files/$id" } catch { continue }
    Get-File $f.hdri.'2k'.hdr.url (Join-Path $dst "Sky\sky.hdr")
    Write-Host "HDRI: $id"; break
}
Write-Host "BITTI"
