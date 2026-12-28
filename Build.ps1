param([string]$OutputPath = (Join-Path $PSScriptRoot 'WhaleDesk.exe'))
$ErrorActionPreference='Stop'
$framework=Join-Path ([Environment]::GetFolderPath('Windows')) 'Microsoft.NET\Framework64\v4.0.30319'
$refs=@('System.dll','System.Core.dll','System.Security.dll','System.Xaml.dll','System.Net.Http.dll','System.Web.Extensions.dll','System.Drawing.dll','System.Windows.Forms.dll','System.IO.Compression.dll','System.IO.Compression.FileSystem.dll')|ForEach-Object {Join-Path $framework $_}
$refs+=@('PresentationCore.dll','PresentationFramework.dll','WindowsBase.dll')|ForEach-Object {Join-Path "$framework\WPF" $_}
$arguments=@('/nologo','/target:winexe','/platform:x64','/codepage:65001','/optimize+',('/out:'+$OutputPath))
$arguments+=('/resource:'+(Join-Path $PSScriptRoot 'Source\NightPage.xaml')+',NightPage.xaml')
$arguments+=('/resource:'+(Join-Path $PSScriptRoot 'Source\ChatRooms.xaml')+',ChatRooms.xaml')
$arguments+=('/resource:'+(Join-Path $PSScriptRoot 'Source\MondaySeeds.dpapi')+',MondaySeeds.dpapi')
$arguments+=('/win32icon:'+(Join-Path $PSScriptRoot 'WhaleDesk.ico'))
foreach($r in $refs){$arguments+=('/reference:'+$r)}
foreach($file in @('MobileApi.cs','MobilePairingStore.cs','MobileHttp.cs','MobileDesktop.cs','MobilePanel.cs')){
 $arguments+=(Join-Path $PSScriptRoot ('Source\'+$file))
}
foreach($file in @('index.html','app.js','app.css','sw.js','manifest.webmanifest','icon.svg','icon-180.png','icon-192.png','icon-512.png')){
 $arguments+=('/resource:'+(Join-Path $PSScriptRoot ('Source\Mobile\'+$file))+',Mobile.'+$file)
}
$arguments+=(Join-Path $PSScriptRoot 'Source\ManualDiagnostics.cs')
$arguments+=(Join-Path $PSScriptRoot 'Source\ScreenshotPlan.cs')
$arguments+=(Join-Path $PSScriptRoot 'Source\DocumentPlan.cs')
$arguments+=(Join-Path $PSScriptRoot 'Source\DocumentMove.cs')
$arguments+=(Join-Path $PSScriptRoot 'Source\DocumentPage.cs')
$arguments+=(Join-Path $PSScriptRoot 'Source\MoveHistoryPanel.cs')
$arguments+=(Join-Path $PSScriptRoot 'Source\ScreenshotClassifier.cs')
$arguments+=(Join-Path $PSScriptRoot 'Source\ScreenshotAuto.cs')
$arguments+=(Join-Path $PSScriptRoot 'Source\ScreenshotMove.cs')
$arguments+=(Join-Path $PSScriptRoot 'Source\ScreenshotPage.cs')
$arguments+=(Join-Path $PSScriptRoot 'Source\ScreenshotPreview.cs')
$arguments+=(Join-Path $PSScriptRoot 'Source\SettingsWindow.cs')
$arguments+=(Join-Path $PSScriptRoot 'Source\CloudTrial.cs')
$arguments+=(Join-Path $PSScriptRoot 'Source\CloudTrialWindow.cs')
$arguments+=(Join-Path $PSScriptRoot 'Source\MoodSession.cs')
$arguments+=(Join-Path $PSScriptRoot 'Source\MoodPanel.cs')
$arguments+=(Join-Path $PSScriptRoot 'Source\FootprintSession.cs')
$arguments+=(Join-Path $PSScriptRoot 'Source\FootprintPanel.cs')
$arguments+=(Join-Path $PSScriptRoot 'Source\PrivateDiary.cs')
$arguments+=(Join-Path $PSScriptRoot 'Source\PrivateDiaryPanel.cs')
$arguments+=@((Join-Path $PSScriptRoot 'Source\Core.cs'),(Join-Path $PSScriptRoot 'Source\App.cs'),(Join-Path $PSScriptRoot 'Source\LocalTools.cs'),(Join-Path $PSScriptRoot 'Source\OperationHelp.cs'),(Join-Path $PSScriptRoot 'Source\Toolbox.cs'),(Join-Path $PSScriptRoot 'Source\ToolPage.cs'),(Join-Path $PSScriptRoot 'Source\AppPicker.cs'))
$arguments+=@((Join-Path $PSScriptRoot 'Source\FileIndex.cs'),(Join-Path $PSScriptRoot 'Source\FilePreview.cs'),(Join-Path $PSScriptRoot 'Source\SystemMonitor.cs'))
$arguments+=@((Join-Path $PSScriptRoot 'Source\AutoMemory.cs'),(Join-Path $PSScriptRoot 'Source\MemoryPanel.cs'))
$arguments+=@((Join-Path $PSScriptRoot 'Source\DiaryStore.cs'),(Join-Path $PSScriptRoot 'Source\DiaryPanel.cs'))
$arguments+=@('DiarySummaryStore.cs','DiarySummarizer.cs','DiarySummaryWindow.cs','DiaryReference.cs','DiaryQuestion.cs','DiaryQuestionWindow.cs') | ForEach-Object {Join-Path $PSScriptRoot ('Source\'+$_)}
$arguments+=@('DiaryGpu.cs','DiaryIdleProbe.cs','IdlePolicy.cs','ProactiveClockPolicy.cs','ProactiveClockStore.cs','ProactiveClock.cs','ProactiveDiagnostics.cs','ProactiveClockPanel.cs','Conversation.cs','DesktopSessions.cs','ArchivedRoomDeletion.cs','ChatRoomStore.cs','ChatRoomContext.cs','ChatRoomSummary.cs','RoomQwen.cs','ChatRoomMemory.cs','DesktopRecall.cs','MondaySeeds.cs','RecallWindow.cs','ChatRoomsWindow.cs','DiscordConversation.cs','SpeechGate.cs','DiscordSpeech.cs','SpeechDelivery.cs','SpeechReviewPanel.cs','DiarySchedulePolicy.cs','DiarySchedule.cs','DiarySchedulePanel.cs','DiaryAutomatic.cs') | ForEach-Object {Join-Path $PSScriptRoot ('Source\'+$_)}
$arguments+=(Join-Path $PSScriptRoot 'Source\AnimatedSpirit.cs')
$arguments+=@('SundayRuntime.cs','SundayProviders.cs','RuntimePanel.cs','SundayTaskEngine.cs','SundayAutonomyRuntime.cs','AgentVerification.cs','TaskFiles.cs','ChatTasks.cs','TaskCards.cs','TaskViews.cs','Vision.cs','VisionUi.cs','LaunchFlow.cs','LaunchUi.cs')|ForEach-Object{Join-Path $PSScriptRoot ('Source\'+$_)}
$arguments+=@('AwayGames.cs','AwayProtocol.cs','AwayClient.cs','AwayButtonTarget.cs','AwayPanel.cs','DiscordBot.cs','DiscordStore.cs','DiscordTasks.cs','DiscordDesktop.cs','DiscordPanel.cs')|ForEach-Object{Join-Path $PSScriptRoot ('Source\'+$_)}
$arguments+=('/reference:'+(Join-Path $framework 'Microsoft.CSharp.dll'))
$arguments+=(Join-Path $PSScriptRoot 'Source\ModelStartup.cs')
$arguments+=(Join-Path $PSScriptRoot 'Source\LlamaServer.cs')
$arguments+=@((Join-Path $PSScriptRoot 'Source\ExperienceMemory.cs'),(Join-Path $PSScriptRoot 'Source\ExperiencePanel.cs'),(Join-Path $PSScriptRoot 'Source\WindowsStartup.cs'))
$shared=@('SecureFiles.cs','SandboxRunner.cs','SafetyPolicy.cs','BackupService.cs')|ForEach-Object{Join-Path $PSScriptRoot ('Source\'+$_)}
$arguments+=$shared
$arguments+=@('Bilibili.cs','BilibiliPanel.cs')|ForEach-Object{Join-Path $PSScriptRoot ('Source\'+$_)}
$arguments+=@('KnowledgeStore.cs','WorkService.cs','SecureTools.cs','SecurePanels.cs','CodexConnection.cs','CodexTasks.cs','CodexPanel.cs','FileOrganizer.cs','ResearchBrowser.cs','AutonomousTasks.cs','CollaborationFlow.cs','AgentPanels.cs')|ForEach-Object{Join-Path $PSScriptRoot ('Source\'+$_)}
& "$framework\csc.exe" @arguments
if($LASTEXITCODE -ne 0){throw 'Build failed'}
$recovery=@('/nologo','/target:winexe','/platform:x64','/codepage:65001',('/out:'+(Join-Path (Split-Path $OutputPath -Parent) 'SundayRecovery.exe')))
foreach($r in $refs){$recovery+=('/reference:'+$r)}
$recovery+=$shared
$recovery+=(Join-Path $PSScriptRoot 'Source\RecoveryEntry.cs')
& "$framework\csc.exe" @recovery
if($LASTEXITCODE -ne 0){throw 'Recovery helper build failed'}

$broker=@('/nologo','/target:winexe','/platform:x64','/codepage:65001','/optimize+',('/out:'+(Join-Path (Split-Path $OutputPath -Parent) 'SundayApprovedRunner.exe')))
foreach($r in $refs){$broker+=('/reference:'+$r)}
$broker+=@('Microsoft.CSharp.dll','System.Management.dll','WPF\UIAutomationClient.dll','WPF\UIAutomationTypes.dll')|ForEach-Object{'/reference:'+(Join-Path $framework $_)}
$broker+=@('SecureFiles.cs','AwayGames.cs','AwayProtocol.cs','AwayNative.cs','AwayProcess.cs','AwayBroker.cs','AwayAcl.cs','AwaySetupRollback.cs','AwayEntry.cs')|ForEach-Object{Join-Path $PSScriptRoot ('Source\'+$_)}
& "$framework\csc.exe" @broker
if($LASTEXITCODE -ne 0){throw 'Approved runner build failed'}
