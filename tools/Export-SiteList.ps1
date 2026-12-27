# Package only the public directory embedded in the suite. Never read a user profile.
[CmdletBinding()]
param([Parameter(Mandatory)][string]$Destination)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$source = Join-Path (Split-Path -Parent $PSScriptRoot) 'src\zero-desk\Efficiency\OfficialSites.tsv'
$rows = @(Import-Csv -LiteralPath $source -Delimiter ([char]9) -Encoding UTF8)
$csv = Join-Path $Destination 'OfficialSites.csv'
$html = Join-Path $Destination 'OfficialSites.html'
if (!$rows.Count -or (Test-Path -LiteralPath $csv) -or (Test-Path -LiteralPath $html)) {
    throw 'Expected a non-empty directory of sites and new output paths.'
}
$groups = [ordered]@{}
$counts = [ordered]@{ '国外' = 0; '国内' = 0 }
$records = foreach ($item in $rows) {
    $link = [Uri]$item.Url
    if ($link.Scheme -ne 'https' -or !$link.Host -or $link.UserInfo -or !$counts.Contains($item.Region)) {
        throw "Invalid official site $($item.Name)"
    }
    foreach ($value in $item.PSObject.Properties.Value) {
        if ($value -match '^\s*[=+@-]') { throw 'Unsafe spreadsheet cell' }
    }
    if (!$groups.Contains($item.Category)) { $groups[$item.Category] = [Collections.ArrayList]::new() }
    $null = $groups[$item.Category].Add($item)
    $counts[$item.Region]++
    [pscustomobject][ordered]@{
        '分类' = $item.Category
        '地区' = $item.Region
        '网站' = $item.Name
        '网址' = $item.Url
        '搜索别名' = $item.Aliases
    }
}
$stats = '{0} 个入口，分为 {1} 类。国外 {2} 个，国内 {3} 个。' -f $rows.Count,$groups.Count,$counts['国外'],$counts['国内']
$nav = [Text.StringBuilder]::new()
$sections = [Text.StringBuilder]::new()
$index = 0
foreach ($group in $groups.GetEnumerator()) {
    $title = [Net.WebUtility]::HtmlEncode($group.Key)
    $null = $nav.AppendLine(('<a href="#group-{0}">{1}<small>{2}</small></a>' -f $index,$title,$group.Value.Count))
    $null = $sections.AppendLine(('<section id="group-{0}"><div class="topic"><h2>{1}</h2><a href="#index">返回目录 ↑</a></div><div class="spread">' -f $index,$title))
    foreach ($region in $counts.Keys) {
        $sites = @($group.Value | Where-Object Region -eq $region)
        $null = $sections.AppendLine(('<div class="col"><h3>{0}<span>{1}</span></h3><ul>' -f $region,$sites.Count))
        foreach ($site in $sites) {
            $url = [Net.WebUtility]::HtmlEncode($site.Url)
            $name = [Net.WebUtility]::HtmlEncode($site.Name)
            $domain = [Net.WebUtility]::HtmlEncode(([Uri]$site.Url).Host)
            $null = $sections.AppendLine(('<li><a href="{0}" target="_blank" rel="noopener noreferrer" title="{1} · {0}"><b>{1}</b><small>{2}</small></a></li>' -f $url,$name,$domain))
        }
        $null = $sections.AppendLine('</ul></div>')
    }
    $null = $sections.AppendLine('</div></section>')
    $index++
}
$template = [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'SiteList.template.html'))
$page = $template.Replace('{{stats}}',$stats).Replace('{{nav}}',$nav.ToString()).Replace('{{sections}}',$sections.ToString())
if ([regex]::Matches($page,'<a href="https://').Count -ne $rows.Count) { throw 'Incomplete offline directory' }
$csvOptions = @{}
if ($PSVersionTable.PSVersion.Major -lt 6) { $csvOptions.NoTypeInformation = $true }
[IO.File]::WriteAllLines($csv,[string[]]($records | ConvertTo-Csv @csvOptions),[Text.UTF8Encoding]::new($true))
[IO.File]::WriteAllText($html,$page,[Text.UTF8Encoding]::new($false))
