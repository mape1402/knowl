function Get-KnOwlEnvironment {
    <# .SYNOPSIS
    Returns private application configuration for existing shared KnOwl storage.
    #>
    param([ValidateSet('dev','qa')][string]$Environment,[string]$Role,[switch]$Docker,[string]$InfrastructureRoot='C:\elysium\infrastructure')
    if(($Environment -eq 'qa') -ne [bool]$Docker){throw 'Development uses dotnet; QA hosting uses Docker.'}
    $settings=@{}
    Get-Content -LiteralPath (Join-Path $InfrastructureRoot "$Environment/.env") | ForEach-Object {if($_ -match '^([^#=]+)=(.*)$'){$settings[$matches[1]]=$matches[2]}}
    foreach($key in @('SQL_KNOWL_PASSWORD','SQL_KNOWL_RUNTIME_PASSWORD','MONGO_KNOWL_PASSWORD')){if(!$settings[$key]){throw 'Provision KnOwl before starting its hosts.'}}
    $sqlServer=if($Docker){"elys-$Environment-sqlserver,1433"}else{'127.0.0.1,14335'}
    $mongoServer=if($Docker){"elys-${Environment}-mongodb:27017"}else{'127.0.0.1:27019'}
    $values=@{ASPNETCORE_ENVIRONMENT=if($Environment -eq 'dev'){'Development'}else{'QA'};TestHosting__Environment=$Environment;TestHosting__Role=$Role;EntraId__TenantId='';EntraId__ClientId='';EntraId__ClientSecret=''}
    switch($Role){
        'control-plane-sql' {$values.ConnectionStrings__KnOwlDb="Server=$sqlServer;Database=KnOwl;User Id=knowl;Password=$($settings.SQL_KNOWL_PASSWORD);Encrypt=True;TrustServerCertificate=True"}
        'runtime-sql' {$values.ConnectionStrings__KnOwlRuntimeDb="Server=$sqlServer;Database=KnOwl;User Id=knowl_runtime;Password=$($settings.SQL_KNOWL_RUNTIME_PASSWORD);Encrypt=True;TrustServerCertificate=True";$values.RuntimeStorage__Schema='knowl_runtime'}
        'control-plane-mongo' {$values.ConnectionStrings__KnOwlDb="mongodb://knowl:$($settings.MONGO_KNOWL_PASSWORD)@$mongoServer/KnOwl?authSource=KnOwl&replicaSet=elys-$Environment-rs&directConnection=true";$values.Mongo__DatabaseName='KnOwl'}
        default {throw 'Unknown KnOwl host role.'}
    }
    return $values
}
Export-ModuleMember -Function Get-KnOwlEnvironment
