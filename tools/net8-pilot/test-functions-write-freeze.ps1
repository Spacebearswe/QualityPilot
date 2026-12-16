param(
	[Parameter(Mandatory)]
	[uri] $FrozenHost,

	[Parameter(Mandatory)]
	[uri] $UnfrozenHost
)

$ErrorActionPreference = 'Stop'

foreach ($hostUri in @($FrozenHost, $UnfrozenHost)) {
	if ($hostUri.Scheme -ne 'http' -or $hostUri.Host -ne '127.0.0.1' -or
		$hostUri.AbsolutePath -ne '/' -or $hostUri.Query -or $hostUri.Fragment -or $hostUri.UserInfo) {
		throw 'Hosts must be HTTP origins on 127.0.0.1, without a path, query, fragment, or credentials.'
	}
}
if ($FrozenHost.Port -eq $UnfrozenHost.Port) {
	throw 'The frozen and unfrozen hosts must use different ports.'
}

function New-PrincipalHeader([string] $role) {
	$json = @{ userId = 'local-test'; identityProvider = 'test'; userRoles = @($role) } | ConvertTo-Json -Compress
	return [Convert]::ToBase64String([Text.Encoding]::UTF8.GetBytes($json))
}

$editor = New-PrincipalHeader 'editor'
$reader = New-PrincipalHeader 'reader'
$approver = New-PrincipalHeader 'approver'
$cases = @(
	@{ Name = 'Frozen: missing principal'; HostUri = $FrozenHost; Path = 'products'; Method = 'POST'; Principal = $null; Expected = 401 }
	@{ Name = 'Frozen: malformed principal'; HostUri = $FrozenHost; Path = 'products'; Method = 'POST'; Principal = 'invalid!'; Expected = 401 }
	@{ Name = 'Frozen: reader write denied'; HostUri = $FrozenHost; Path = 'products'; Method = 'POST'; Principal = $reader; Expected = 403 }
	@{ Name = 'Frozen: editor approval denied'; HostUri = $FrozenHost; Path = 'approvals'; Method = 'POST'; Principal = $editor; Expected = 403 }
	@{ Name = 'Frozen: editor write blocked'; HostUri = $FrozenHost; Path = 'products'; Method = 'POST'; Principal = $editor; Expected = 503 }
	@{ Name = 'Frozen: approver write blocked'; HostUri = $FrozenHost; Path = 'approvals'; Method = 'POST'; Principal = $approver; Expected = 503 }
	@{ Name = 'Frozen: reader reaches read handler'; HostUri = $FrozenHost; Path = 'documents/1/invalid'; Method = 'GET'; Principal = $reader; Expected = 404 }
	@{ Name = 'Unfrozen: missing principal'; HostUri = $UnfrozenHost; Path = 'products'; Method = 'POST'; Principal = $null; Expected = 401 }
	@{ Name = 'Unfrozen: reader write denied'; HostUri = $UnfrozenHost; Path = 'products'; Method = 'POST'; Principal = $reader; Expected = 403 }
	@{ Name = 'Unfrozen: editor reaches write handler'; HostUri = $UnfrozenHost; Path = 'products'; Method = 'POST'; Principal = $editor; Expected = 400 }
)

foreach ($case in $cases) {
	$headers = @{}
	if ($case.Principal) {
		$headers['x-ms-client-principal'] = $case.Principal
	}
	$request = @{
		Uri = [uri]::new($case.HostUri, "api/$($case.Path)")
		Method = $case.Method
		Headers = $headers
		SkipHttpErrorCheck = $true
		MaximumRedirection = 0
	}
	if ($case.Method -eq 'POST') {
		$request.ContentType = 'application/json'
		$request.Body = 'invalid'
	}
	$response = Invoke-WebRequest @request
	if ($response.StatusCode -ne $case.Expected) {
		throw "$($case.Name): expected HTTP $($case.Expected), received HTTP $($response.StatusCode)."
	}
	if ($case.Expected -eq 503 -and $response.Content -notmatch 'Writes are temporarily disabled') {
		throw "$($case.Name): the freeze response body was not returned."
	}
	if ($case.Name -eq 'Unfrozen: editor reaches write handler' -and $response.Content -notmatch 'Invalid product JSON') {
		throw "$($case.Name): the product handler's validation response was not returned."
	}
	Write-Output "$($case.Name): HTTP $($response.StatusCode)"
}
