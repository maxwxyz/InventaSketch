# Scenario: two PowerPoint windows own independent sidebar editors; a stale command after a slide change is rejected.
param($S)
$addin = $S.AddIn
$deckA = $S.App.ActivePresentation
$firstA = $S.Slide
$secondA = $deckA.Slides.Add(2, 12)
$windowA = $deckA.Windows.Item(1)
$windowA.View.GotoSlide(1)

function Wait-Review([string]$Description, [scriptblock]$Probe, [int]$Seconds = 25) {
    $watch = [Diagnostics.Stopwatch]::StartNew()
    do {
        $value = & $Probe
        if ($value) { return $value }
        Start-Sleep -Milliseconds 150
    } while ($watch.Elapsed.TotalSeconds -lt $Seconds)
    $snapshot = [string]$addin.SidebarState()
    throw "Timed out waiting for $Description. Last native sidebar state: $snapshot"
}

# Observe the active native pane's published context and actual acknowledgements. WebView scripts only drive actions.
function Editor-State {
    $json = [string]$addin.SidebarState()
    if ($json) { $json | ConvertFrom-Json }
}
function Ready-Editor($deck) {
    Wait-Review "the active WebView handshake for $($deck.Name)" {
        $status = Editor-State
        if ($status.ready -and $status.context -and $status.presentation -eq $deck.Name) { $status }
    } 110
}
function Wait-Reply([int]$Request) {
    Wait-Review "native ACK for WebView request $Request" {
        $status = Editor-State
        if ($status.script.Error) { throw $status.script.Error }
        if ($status.request -eq $Request) { $status }
    } 70
}
function Wait-Page([string]$Description, [string]$Condition) {
    # Only retry this read-only DOM probe. Every mutating WebView command is sent exactly once.
    [void](Wait-Review $Description {
        $previous = (Editor-State).script.Id
        if (-not $addin.SidebarScript($Condition)) { return }
        $run = Wait-Review 'completion of the read-only library probe on the WebView UI thread' {
            $latest = (Editor-State).script
            if ($latest.Id -gt $previous -and $latest.Completed) { $latest }
        } 70
        if ($run.Error) { throw $run.Error }
        $run.BooleanResult
    } 110)
}
function Library-Ready {
    Wait-Page 'the first entries of the current WebView library' 'Boolean(document.querySelector(''button.isk-lib-item[data-item]''))'
}
# The list creates its entries only near the visible part; the search brings the resistor there.
function Search-Resistor {
    $search = '(() => { const f = document.querySelector(''.isk-search''); f.value = ''resistor''; f.dispatchEvent(new Event(''input'')); })()'
    if (-not $addin.SidebarScript($search)) { throw 'The visible WebView did not accept the search.' }
    Wait-Page 'the resistor button in the current WebView library' 'Boolean(document.querySelector(''button[data-item="elec.resistor"]''))'
}
# Entries and thumbnails come on demand: every visible entry has its image, most of the library has no entry yet.
$thumbnailsShown = @'
(() => {
  const grid = document.querySelector('.isk-lib-grid');
  if (!grid) return false;
  const view = grid.getBoundingClientRect(), entries = [...grid.querySelectorAll('.isk-lib-item')];
  const visible = entries.filter((e) => { const r = e.getBoundingClientRect(); return r.bottom > view.top && r.top < view.bottom; });
  return visible.length > 0 && visible.every((e) => e.querySelector('img').naturalWidth > 0)
    && entries.length < Number(entries[0].getAttribute('aria-setsize')) / 2;
})()
'@
function Post-Editor($command) {
    $json = $command | ConvertTo-Json -Compress
    if (-not $addin.SidebarScript("chrome.webview.postMessage($json)")) { throw 'The visible WebView did not accept the script.' }
}

Assert-Isk $S ([bool]$addin.Editor($true)) 'window A opens its editor'
$stateA = Ready-Editor $deckA
$deckB = $S.App.Presentations.Add(-1)
$firstB = $deckB.Slides.Add(1, 12)
$windowB = $deckB.Windows.Item(1)
$windowB.Activate()
$windowB.View.GotoSlide(1)
Assert-Isk $S ($deckA.Name -ne $deckB.Name) 'the two test presentations have distinct names'
[void](Wait-Review 'the second active presentation' { $S.App.ActivePresentation.Name -eq $deckB.Name })
Assert-Isk $S (-not (Editor-State)) 'opening B does not reuse the visible editor from A'
Assert-Isk $S ([bool]$addin.Editor($true)) 'window B opens its own editor'
$stateB = Ready-Editor $deckB
Assert-Isk $S ($stateA.pane -ne $stateB.pane -and $stateB.context -ne $stateA.context) 'both actual WebViews complete their independent native handshakes'
$windowA.Activate()
[void](Wait-Review 'the first active presentation' { $S.App.ActivePresentation.Name -eq $deckA.Name })
$stateA = Ready-Editor $deckA
Library-Ready
Wait-Page 'the drawings of the visible library entries' $thumbnailsShown
Assert-Isk $S $true 'the visible library entries show their drawings, most others are not created yet'
$old = $stateA.context
$beforeA1 = $firstA.Shapes.Count
$beforeA2 = $secondA.Shapes.Count
$windowA.View.GotoSlide(2)
$current = Wait-Review 'a fresh context for the second slide of A' {
    $status = Editor-State
    if ($status.slideId -eq $secondA.SlideID -and $status.context -and $status.context -ne $old) { $status.context }
}
Assert-Isk $S ($current -ne $old) 'changing slides gives A a new host-owned context'
Post-Editor @{ type = 'place'; id = 9001; context = $old; itemId = 'elec.resistor' }
$ack = Wait-Reply 9001
Write-IskInfo ("stale command: " + ($ack | ConvertTo-Json -Compress))
Assert-Isk $S ($ack.accepted -eq $false -and [bool]$ack.error) 'the host rejects the stale placement and explains it'
Assert-Isk $S ($firstA.Shapes.Count -eq $beforeA1 -and $secondA.Shapes.Count -eq $beforeA2) 'the rejected command leaves both slides in A untouched'

$windowB.Activate()
[void](Wait-Review 'the second active presentation' { $S.App.ActivePresentation.Name -eq $deckB.Name })
$returnB = Ready-Editor $deckB
Assert-Isk $S ($returnB.pane -eq $stateB.pane -and $returnB.context -ne $stateB.context) 'B resumes its original pane with a fresh command context'
$tokenB = $returnB.context
Library-Ready
Search-Resistor

# Click the real library button to exercise the TypeScript COM bridge included in the installed App bundle.
$beforeB = $firstB.Shapes.Count
$clickLibrary = @'
(() => {
  const button = () => document.querySelector('button[data-item="elec.resistor"]');
  const item = button();
  if (item) { item.click(); return; }
  const observer = new MutationObserver(() => {
    const rendered = button();
    if (rendered) { observer.disconnect(); rendered.click(); }
  });
  observer.observe(document.body, {childList:true, subtree:true});
})()
'@
Assert-Isk $S ([bool]$addin.SidebarScript($clickLibrary)) 'the ready WebView in B accepts the library-button click'
[void](Wait-Review 'a resistor placed by the library of B' { $firstB.Shapes.Count -gt $beforeB } 60)
$resistors = @($firstB.Shapes | Where-Object { (Get-IskModel $_) -match '"elec\.resistor"' })
Assert-Isk $S ($resistors.Count -eq 1 -and $firstB.Shapes.Count -eq $beforeB + 1) 'the actual library click in B inserts one editable resistor on B'
Assert-Isk $S ($firstA.Shapes.Count -eq $beforeA1 -and $secondA.Shapes.Count -eq $beforeA2) 'placing in B leaves both slides of A untouched'

# A batch that contains an unreadable existing shape must not delete its valid sibling first.
$broken = $firstB.Shapes.AddShape(1, 10, 10, 12, 12)
$broken.Name = 'ISK:elec.resistor:reviewUnreadable'
$broken.Tags.Add('ISK_ID', 'reviewUnreadable')
$broken.Tags.Add('ISK_MODEL', 'unreadable-model')
$goodName = $resistors[0].Name
Post-Editor @{ type = 'units'; id = 9002; context = $tokenB; units = @(); remove = @($resistors[0].Tags.Item('ISK_ID'), 'reviewUnreadable') }
$refused = Wait-Reply 9002
Assert-Isk $S ($refused.accepted -eq $false -and [bool]$refused.error) 'B refuses a batch that includes an unreadable native element'
Assert-Isk $S ($firstB.Shapes.Count -eq $beforeB + 2 -and (Get-IskModel $firstB.Shapes.Item($goodName)) -match '"elec\.resistor"') 'both shapes survive the rejected deletion batch'

Assert-Isk $S (-not $addin.Editor($false)) 'hiding the editor in B affects B'
$windowA.Activate()
[void](Wait-Review 'the first active presentation' { $S.App.ActivePresentation.Name -eq $deckA.Name })
$stillA = Ready-Editor $deckA
Assert-Isk $S ($stillA.pane -eq $stateA.pane -and $stillA.request -eq 9001) 'A retains its original visible WebView after B is hidden'
