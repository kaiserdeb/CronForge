# CronForge.Example.WindowsService.PluginHost

Host de ejemplo como Windows Service que carga el ensamblado compilado de `CronForge.ExamplePlugin`.

## Qué hace

1. Compila `examples/CronForge.ExamplePlugin`
2. Copia `CronForge.ExamplePlugin.dll` a `plugins/` del host
3. Arranca CronForge como Windows Service con carga de plugins

## Ejecutar localmente

```bash
dotnet run --project examples/CronForge.Example.WindowsService.PluginHost
```

Abre:

- `/api/cronforge/dashboard`
- `/api/cronforge/jobs`

## Publicar e instalar como servicio

```cmd
dotnet publish examples\CronForge.Example.WindowsService.PluginHost -c Release -o C:\CronForgePluginHost

sc create CronForgePluginHost binPath= "C:\CronForgePluginHost\CronForge.Example.WindowsService.PluginHost.exe" start= auto
sc start CronForgePluginHost
```

## Notas

- El host usa `CronForge.Persistence.InMemory` para simplificar el ejemplo.
- Los jobs vienen del assembly `CronForge.ExamplePlugin.dll`, no de clases registradas directamente en el host.
