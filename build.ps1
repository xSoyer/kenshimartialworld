param([switch]$Test,[int]$Duels=0,[string]$MeitouDir=$env:MEITOU_DIR)
$ErrorActionPreference='Stop'
Set-Location $PSScriptRoot
if(!$MeitouDir){throw "Set MEITOU_DIR or pass -MeitouDir pointing to Kenshi\versions\0.56.0"}
$v=(Resolve-Path -LiteralPath $MeitouDir).Path
$sdk=dotnet --list-sdks | Where-Object {$_ -match '^9\.'} | Select-Object -Last 1
if($sdk -notmatch '^([^ ]+) \[(.+)\]'){throw "Install the .NET 9 SDK to build Martial World"}
$csc=Join-Path $Matches[2] "$($Matches[1])\Roslyn\bincore\csc.dll"
$refs=foreach($name in 'System.Private.CoreLib','System.Runtime','System.Collections','System.Collections.Concurrent','System.Linq','System.Numerics.Vectors','System.Console','System.Memory','System.Text.Json','System.Text.Encodings.Web','System.IO.Compression','System.IO.Compression.Brotli','System.Reflection.Emit.ILGeneration','System.Reflection.Primitives','System.Threading','System.IO.FileSystem','Meitou.Core','Meitou.Data','Meitou.Simulation','MeitouClient','0Harmony','Silk.NET.Input.Common','Silk.NET.Core','Silk.NET.Maths'){"/r:$v\$name.dll"}
$target=Split-Path $v -Leaf
if($target -notmatch '^[0-9]+[.][0-9]+[.][0-9]+$'){throw 'Expected a numbered Meitou version directory'}
if($Test -or $Duels){
  & "$PSScriptRoot\build.ps1" -MeitouDir $v
  if($LASTEXITCODE){exit $LASTEXITCODE}

  New-Item -ItemType Directory -Force build/$target | Out-Null
  if(!(Test-Path build\$target\coreclr.dll)){Copy-Item "$v\*.dll" build/$target}
  Copy-Item "$v\MeitouClient.runtimeconfig.json" build\$target\check.runtimeconfig.json
  dotnet $csc /nologo /nostdlib /nullable:enable /define:COMBAT_LAB @refs /resource:RC2.keys,RC2.keys RC2.cs RC2Pose.cs Meditation.cs Scribe.cs Fields.cs WorkOrder.cs Compatibility.cs /resource:MeitouHooks.txt,MeitouHooks Mod.cs ArtFlash.cs Multiplayer.cs NetCommands.cs Roads56.cs Politics78.cs Careers.cs Muster.cs Charter.cs Downtime.cs Disciplines.cs Styles78.cs Clans.cs Social.cs HallWork.cs Apothecary.cs Missions.cs Administration.cs Territory.cs Fieldwork.cs Conversations.cs Path.cs Strikes.cs School.cs Controls.cs Society.cs Journal.cs NativeArts.cs Dock.cs Markers.cs Martial.cs Training.cs Lessons.cs Realm.cs RealmHud.cs Stats.cs HomeRobes.cs Creator.cs Folios.cs Meridians.cs Techniques.cs Tactics.cs Impairment.cs Retreat.cs Clinical.cs Refining.cs Orders.cs Halls.cs Induction.cs Chapters.cs NpcTraining.cs Exam.cs Economy.cs Encounters.cs FriendlyCombat.cs TournamentGround.cs Jianghu.cs Legends.cs Living.cs Scars.cs Depth.cs Heritage.cs Circuit.cs Culture.cs Customs.cs Workshop.cs Afterfall.cs Frontiers.cs FrontierData.cs WorldModule.cs SunCompound.cs Grounds.cs SunHomes.cs SunFacilities.cs HubDistrict.cs ServiceProtection.cs Population56.cs Voices.cs Gazette.cs OldEmpire.cs Liberation.cs RegionalLore.cs /out:build\$target\check.dll Check.cs NetCommandTests.cs Roads56Tests.cs PoliticsTests.cs CareersTests.cs DisciplineTests.cs StylesTests.cs Heirlooms.cs HeirloomTests.cs Population56Tests.cs FieldsTests.cs ScribeTests.cs CushionTests.cs SchoolTests.cs Phase9Duels.cs Duels.cs TechniqueTests.cs TacticsTests.cs ImpairmentTests.cs RetreatTests.cs ClinicalTests.cs RefiningTests.cs HallTests.cs NpcTests.cs FolioTests.cs EconomyTests.cs EncounterTests.cs JianghuTests.cs LivingTests.cs ScarTests.cs DepthTests.cs HeritageTests.cs CircuitTests.cs FrontiersTests.cs WorkshopTests.cs AfterfallTests.cs CustomsTests.cs OldEmpireTests.cs LiberationTests.cs RegionalLoreTests.cs
  if(!$LASTEXITCODE){dotnet exec build\$target\check.dll compatibility}
  if(!$LASTEXITCODE -and $Duels){dotnet exec build\$target\check.dll (Split-Path (Split-Path $v)) duels $Duels; exit $LASTEXITCODE}
  if(!$LASTEXITCODE){dotnet exec build\$target\check.dll (Split-Path (Split-Path $v))}
  if(!$LASTEXITCODE){dotnet exec build\$target\check.dll (Split-Path (Split-Path $v)) 'mod/Kenshi Martial World/Kenshi Martial World.mod'}
  if(!$LASTEXITCODE){dotnet exec build\$target\check.dll (Split-Path (Split-Path $v)) 'mod/Kenshi Martial World/Kenshi Martial World.mod' chapters}
  exit $LASTEXITCODE
}
dotnet $csc /nologo /nostdlib /nullable:enable /warnaserror /deterministic /optimize /target:library @refs '/out:mod/Kenshi Martial World/MartialWorld.dll' Heirlooms.cs RC2.cs Meditation.cs Scribe.cs Fields.cs WorkOrder.cs Compatibility.cs /resource:MeitouHooks.txt,MeitouHooks Mod.cs ArtFlash.cs Multiplayer.cs NetCommands.cs Roads56.cs Politics78.cs Careers.cs Muster.cs Charter.cs Downtime.cs Disciplines.cs Styles78.cs Clans.cs Social.cs HallWork.cs Apothecary.cs Missions.cs Administration.cs Territory.cs Fieldwork.cs Conversations.cs Path.cs Strikes.cs School.cs Controls.cs Society.cs Journal.cs NativeArts.cs Dock.cs Markers.cs Martial.cs Training.cs Lessons.cs Realm.cs RealmHud.cs Stats.cs HomeRobes.cs Creator.cs Folios.cs Meridians.cs Techniques.cs Tactics.cs Impairment.cs Retreat.cs Clinical.cs Refining.cs Orders.cs Halls.cs Induction.cs Chapters.cs NpcTraining.cs Exam.cs Economy.cs Encounters.cs FriendlyCombat.cs TournamentGround.cs Jianghu.cs Legends.cs Living.cs Scars.cs Depth.cs Heritage.cs Circuit.cs Culture.cs Customs.cs Workshop.cs Afterfall.cs Frontiers.cs FrontierData.cs WorldModule.cs SunCompound.cs Grounds.cs SunHomes.cs SunFacilities.cs HubDistrict.cs ServiceProtection.cs Population56.cs Voices.cs Gazette.cs OldEmpire.cs Liberation.cs RegionalLore.cs
if($LASTEXITCODE){exit $LASTEXITCODE}
function Write-ModHeader([string]$Name,[string]$Description,[string]$Folder='mod') {
  $writer=[IO.BinaryWriter]::new([IO.File]::Create("$PSScriptRoot\$Folder\$Name\$Name.mod"))
  try {
    $writer.Write(16); $writer.Write(1)
    foreach($s in $Name,$Description,'', ''){
      $bytes=[Text.Encoding]::UTF8.GetBytes($s)
      $writer.Write($bytes.Length); $writer.Write($bytes)
    }
    $writer.Write(0); $writer.Write(0)
  }finally{$writer.Dispose()}
}
Write-ModHeader 'Kenshi Martial World' 'Martial cultivation, Battle Arts and ten sects in the ruins of Kenshi.'
