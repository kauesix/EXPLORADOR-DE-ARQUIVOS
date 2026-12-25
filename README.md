# Explorador de Arquivos

Recriação do Explorador de Arquivos do Windows 11 em C#/WPF. Código próprio: usa só as APIs públicas do Windows Shell, sem código ou recursos extraídos do Explorer. Os ícones dos arquivos vêm do seu próprio Windows; os da barra são Fluent UI System Icons (Microsoft, licença MIT).

- **Executar:** baixe [`dist/Explorador.exe`](dist/Explorador.exe) (Windows 10/11 de 64 bits; usa o .NET Framework 4.8, que já vem no sistema).
- **Compilar:** instale o SDK do .NET e rode `dotnet build -c Release`.
- **Testar:** `Explorador.exe --autoteste C:\alguma\pasta` cria arquivos temporários ali, exercita as operações e grava `resultado.txt`.
- **Preferências e registro de erros:** `%APPDATA%\Explorador`.

| Arquivo | Conteúdo |
|---|---|
| `MainWindow*.cs` | janela, guias, navegação, comandos, menus e atalhos |
| `FileView.cs` | lista de arquivos: modos, colunas, grupos, seleção, arrastar e soltar |
| `FileOps.cs` | copiar, mover, excluir, desfazer, ZIP e menu nativo |
| `Shell.cs`, `Native.cs` | leitura de pastas, Lixeira e rede pelas APIs do Windows |
