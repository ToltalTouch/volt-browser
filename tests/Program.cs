using Volt;

int checks = 0;
void Check(bool value, string name) { if (!value) throw new Exception(name); checks++; }
Check(!ResourcePolicy.MemoryPressure(false, 1_200_000_000L), "Threshold boundary");
Check(ResourcePolicy.MemoryPressure(false, 1_200_000_001L), "Enter pressure");
Check(ResourcePolicy.MemoryPressure(true, 1_100_000_000L), "Hysteresis");
Check(!ResourcePolicy.MemoryPressure(true, 1_000_000_000L), "Exit pressure");
var range=new TabRangeSelection<string>();
var order=new List<string>{"A","B","C","D","E","F"};
range.Click(order,"B",false);range.Click(order,"E",true);
Check(range.Items.SetEquals(new[]{"B","C","D","E"}),"Forward inclusive range");
range.Click(order,"A",true);Check(range.Items.SetEquals(new[]{"A","B"}),"Reverse keeps original anchor");
range.Click(order,"D",false);range.Click(order,"B",true);
Check(range.Items.SetEquals(new[]{"B","C","D"}),"Backward range");
range.Click(order,"D",true);Check(range.Items.SetEquals(new[]{"D"}),"Same endpoint");
order.Remove("D");range.Prune(order);Check(range.Items.Count==0,"Removed anchor pruned");
range.Click(order,"F",true);Check(range.Items.SetEquals(new[]{"F"}),"Missing anchor fallback");
var sequence=new[]{"A","B","C","D","E","F"};
Check(TabBlockMove.Move(sequence,new[]{"D","E","F"},0).SequenceEqual(new[]{"D","E","F","A","B","C"}),"Move last three to front");
Check(TabBlockMove.Move(sequence,new[]{"A","B","C"},6).SequenceEqual(new[]{"D","E","F","A","B","C"}),"Move first three to end");
Check(TabBlockMove.Move(sequence,new[]{"C","B"},3).SequenceEqual(sequence),"Drop inside block, preserve original order");
Check(TabBlockMove.Move(sequence,sequence,4).SequenceEqual(sequence),"All tabs block");
Check(TabBlockMove.Move(sequence,Array.Empty<string>(),0).SequenceEqual(sequence),"Empty block");
for(int slot=0;slot<=sequence.Length;slot++)
{
 var moved=TabBlockMove.Move(sequence,new[]{"D","E","F"},slot);
 Check(moved.Count==sequence.Length && moved.Distinct().Count()==sequence.Length,"Preserve identities "+slot);
 Check(moved.Where(x=>x is "D" or "E" or "F").SequenceEqual(new[]{"D","E","F"}),"Block order "+slot);
}
for(int source=0;source<sequence.Length;source++)
for(int slot=0;slot<=sequence.Length;slot++)
{
 var item=sequence[source];var reordered=TabBlockMove.Move(sequence,new[]{item},slot);
 Check(reordered.IndexOf(item)==ResourcePolicy.MoveTabIndex(source,slot,sequence.Length)
     && reordered.Where(x=>x!=item).SequenceEqual(sequence.Where(x=>x!=item)),"Single and group move parity "+source+"/"+slot);
}
Check(TabCloseSelection.Next(sequence,new[]{"B","C"},"E")=="E","Closing background keeps active");
Check(TabCloseSelection.Next(sequence,new[]{"C"},"C")=="D","Close active selects right neighbor");
Check(TabCloseSelection.Next(sequence,new[]{"F"},"F")=="E","Close last selects left neighbor");
Check(TabCloseSelection.Next(sequence,new[]{"B","C","D"},"C")=="E","Close range selects final survivor");
Check(TabCloseSelection.Next(sequence,sequence,"C") is null,"Close all has no survivor");
Check(TabCloseSelection.Next(sequence,new[]{"B"},null)=="A","Missing active selects first survivor");
// Navegações reais e esquemas que nunca devem ser executados pela barra.
foreach (var (input, expected) in new[]
{
    ("youtube.com", "https://youtube.com"),
    ("  https://example.com/a?q=1  ", "https://example.com/a?q=1"),
    ("http://localhost:8000", "http://localhost:8000"),
    ("memória ram", "https://www.google.com/search?q=mem%C3%B3ria%20ram"),
    ("javascript:alert(1)", "https://www.google.com/search?q=javascript%3Aalert%281%29"),
    ("file:///C:/Windows", "https://www.google.com/search?q=file%3A%2F%2F%2FC%3A%2FWindows")
}) Check(ResourcePolicy.Address(input) == expected, "Endereço: " + input);
// Correspondência de domínio: não bloquear páginas que só citam o rastreador.
foreach (var (url, blocked) in new[]
{
    ("https://www.google-analytics.com/g/collect", true),
    ("https://google-analytics.com/g/collect", true),
    ("https://A.Clarity.MS/x", true),
    ("https://notgoogle-analytics.com/x", false),
    ("https://google-analytics.com.example.org/x", false),
    ("https://example.org/?next=google-analytics.com", false),
    ("https://www.youtube.com/watch?v=123", false),
    ("https://i.ytimg.com/image.jpg", false),
    ("not a URL", false)
}) Check(ResourcePolicy.IsTracker(url) == blocked, "Rastreador: " + url);
// Atividades que não podem ser interrompidas pelo gerenciamento automático.
Check(ResourcePolicy.CanSleep(false, true, false, false, 0, false), "Aba ociosa deve ser elegível");
Check(!ResourcePolicy.CanSleep(true, true, false, false, 0, false), "Aba selecionada protegida");
Check(!ResourcePolicy.CanSleep(false, false, false, false, 0, false), "Aba nativa sem motor protegida");
Check(!ResourcePolicy.CanSleep(false, true, true, false, 0, false), "Carregamento protegido");
Check(!ResourcePolicy.CanSleep(false, true, false, true, 0, false), "Aba fixada protegida");
Check(!ResourcePolicy.CanSleep(false, true, false, false, 1, false), "Download protegido");
Check(!ResourcePolicy.CanSleep(false, true, false, false, 0, true), "Áudio protegido");
// Inserção deve preservar o conjunto existente e posicionar a nova aba depois da atual.
Check(ResourcePolicy.NewTabIndex(0, 1) == 1, "Nova aba após a primeira");
Check(ResourcePolicy.NewTabIndex(2, 5) == 3, "Nova aba no meio da faixa");
Check(ResourcePolicy.NewTabIndex(4, 5) == 5, "Nova aba depois da última");
Check(ResourcePolicy.NewTabIndex(-1, 0) == 0, "Primeira aba antes do botão +");
Check(!ResourcePolicy.ShouldUnload(false, TimeSpan.FromHours(1), true), "Modo forte desligado nunca descarta");
Check(!ResourcePolicy.ShouldUnload(true, TimeSpan.FromSeconds(179), true), "Modo forte respeita prazo");
Check(ResourcePolicy.ShouldUnload(true, TimeSpan.FromSeconds(180), true), "Modo forte libera ao atingir prazo");
Check(!ResourcePolicy.ShouldUnload(true, TimeSpan.FromHours(1), false), "Modo forte preserva aba protegida");
Check(ResourcePolicy.SleepProtection(false, true, false, false, 1, false) == "Download em andamento", "Diagnóstico de download");
Check(ResourcePolicy.SleepProtection(false, true, false, false, 0, true) == "Áudio em reprodução", "Diagnóstico de áudio");
Check(ResourcePolicy.SleepProtection(true, true, false, false, 0, false) == "Em uso", "Diagnóstico de seleção");
Check(ResourcePolicy.MoveTabIndex(0, 4, 4) == 3, "Arrastar primeira para o fim");
Check(ResourcePolicy.MoveTabIndex(3, 0, 4) == 0, "Arrastar última para início");
Check(ResourcePolicy.MoveTabIndex(1, 2, 4) == 1, "Soltar ao lado de si mantém posição");
Check(ResourcePolicy.MoveTabIndex(2, 1, 4) == 1, "Mover aba para esquerda");
Check(ResourcePolicy.MoveTabIndex(0, 1, 1) == 0, "Única aba não sai da faixa");
Check(ResourcePolicy.ShouldUnload(true, TimeSpan.FromSeconds(45), true, 3), "Meta de duas páginas libera excedente parado");
Check(!ResourcePolicy.ShouldUnload(true, TimeSpan.FromSeconds(44), true, 8), "Meta respeita tempo mínimo");
Check(!ResourcePolicy.ShouldUnload(true, TimeSpan.FromSeconds(100), true, 2), "Meta mantém duas páginas quentes");
Check(!ResourcePolicy.ShouldUnload(true, TimeSpan.FromSeconds(100), false, 8), "Meta não descarta aba protegida");
Check(!ResourcePolicy.ShouldUnload(false, TimeSpan.FromSeconds(100), true, 8), "Meta desligada não descarta excedentes");
// Tamanhos reais de faixa: abas completas e botões dentro da largura disponível.
foreach (int width in new[] { 360, 760, 1280, 1920, 3840 })
foreach (int count in new[] { 1, 2, 5, 12, 100 })
{
    var layout = TabLayout.Calculate(count, width, 0, count - 1, true);
    Check(layout.Visible > 0 && layout.Start >= 0 && layout.Start + layout.Visible <= count, "Intervalo visível válido");
    Check(count - 1 >= layout.Start && count - 1 < layout.Start + layout.Visible, "Selecionada aparece por inteiro");
    float lastButton = 8 + layout.Visible * (layout.Width + 4) + 4 + 22 + (layout.Overflow ? 56 : 0);
    Check(lastButton <= width, "Abas e + sem corte nem sobreposição");
}
Check(TabLayout.Calculate(0, 760, 0, -1, false).Visible == 0, "Faixa vazia preserva botão +");
Check(SidebarLayout.Width(1600,760)==760,"Wide sidebar keeps preferred width");
Check(SidebarLayout.Width(708,760)==443,"Sidebar leaves the page clickable on a small viewport");
Check(SidebarLayout.Width(1600,100)==340,"Sidebar minimum width");
foreach(int viewport in new[]{0,200,500,708,1240,1920,3840})
foreach(int preferred in new[]{-100,0,340,760,2000,5000})
{
    int width=SidebarLayout.Width(viewport,preferred);
    Check(width>=0 && width+Math.Min(265,viewport)<=viewport,"Overlay never exceeds the viewport");
}
foreach(float dpi in new[]{1f,1.25f,1.5f,2f})
{
    var visual=new System.Drawing.RectangleF(8*dpi,6*dpi,198*dpi,24*dpi);
    var hit=TabLayout.HitBounds(visual,36*dpi,2*dpi);
    Check(hit.Contains(20*dpi,0),"Top edge selects tab");
    Check(hit.Contains(20*dpi,3*dpi),"Above rounded shape selects tab");
    Check(hit.Contains(20*dpi,35*dpi),"Bottom of strip selects tab");
    Check(hit.Contains(207*dpi,0),"Small divider gap remains clickable");
    Check(!hit.Contains(20*dpi,-dpi),"Outside strip above is excluded");
    Check(!hit.Contains(20*dpi,36*dpi),"Toolbar below is excluded");
    Check(!hit.Contains(5*dpi,0),"Empty title space remains draggable");
    Check(!hit.Contains(210*dpi,0),"Next tab target is separate");
}

Check(PasswordRules.Origin("https://EXAMPLE.test:443/login")=="https://example.test","Password origin canonicalization");
Check(PasswordRules.Origin("http://example.test")!=PasswordRules.Origin("https://example.test"),"Password scheme isolation");
Check(PasswordRules.Origin("https://example.test:8443")!=PasswordRules.Origin("https://example.test"),"Password port isolation");
Check(PasswordRules.Origin("https://example.test.evil.test")!=PasswordRules.Origin("https://example.test"),"Password hostname isolation");
Check(PasswordRules.Origin("https://u:p@example.test") is null,"Reject credential URLs");
Check(PasswordRules.Origin("javascript:alert(1)") is null,"Reject non-web origins");
var passwordCsv=Path.GetTempFileName();
try
{
    File.WriteAllText(passwordCsv,"\uFEFFname,url,username,password\nExample,https://example.test/login,\"user,one\",\"FAKE quote \"\" and\nnewline\"\n");
    var imported=PasswordRules.ReadCsv(passwordCsv);
    Check(imported.Entries.Count==1 && imported.Skipped==0,"Import quoted CSV with multiline password");
    Check(imported.Entries[0].Password=="FAKE quote \" and\nnewline","Preserve password bytes after CSV unquoting");
    Check(imported.Entries[0].Username=="user,one","Preserve quoted username");
    File.WriteAllText(passwordCsv,"url;username;password\nhttps://example.test;u;FAKE\n");
    Check(PasswordRules.ReadCsv(passwordCsv).Entries[0].Password=="FAKE","Import semicolon CSV");
    File.WriteAllText(passwordCsv,"login_uri,login_username,login_password\nhttps://example.test,u,FAKE\n");
    Check(PasswordRules.ReadCsv(passwordCsv).Entries.Count==1,"Import alternate export columns");
    File.WriteAllText(passwordCsv,"url,username,password\njavascript:bad,u,FAKE\nhttps://example.test,u,\nhttps://valid.test,u,FAKE\n");
    var filtered=PasswordRules.ReadCsv(passwordCsv);
    Check(filtered.Skipped==2 && filtered.Entries.Count==1,"Skip unsafe origins and empty passwords");
    var merged=PasswordRules.Merge(new[]{new PasswordEntry("https://example.test","u","FAKE old")},
        new[]{new PasswordEntry("https://example.test","u","FAKE new"),new PasswordEntry("https://example.test","v","FAKE second")},out int added,out int updated);
    Check(merged.Count==2 && added==1 && updated==1,"Merge passwords by exact origin and username");
    File.WriteAllText(passwordCsv,"url,password,password\nhttps://example.test,FAKE,FAKE\n");
    bool duplicateRejected=false;try{PasswordRules.ReadCsv(passwordCsv);}catch(InvalidDataException){duplicateRejected=true;}
    Check(duplicateRejected,"Reject duplicate export headers");
}
finally{File.Delete(passwordCsv);}
foreach(int minutes in new[]{1,3,5,10,15,30,60})
{
    Check(!ResourcePolicy.SleepDue(minutes,TimeSpan.FromSeconds(minutes*60-1)),"Prazo configurável preserva até o limite");
    Check(ResourcePolicy.SleepDue(minutes,TimeSpan.FromMinutes(minutes)),"Prazo configurável permite hibernação no limite");
}
Check(!ResourcePolicy.SleepDue(0,TimeSpan.FromDays(10)),"Nunca desativa hibernação por tempo");
Check(!ResourcePolicy.PositionPriority(-1,3),"Índice ausente não recebe prioridade");
Check(ResourcePolicy.PositionPriority(0,3) && ResourcePolicy.PositionPriority(1,3) && ResourcePolicy.PositionPriority(2,3) && !ResourcePolicy.PositionPriority(3,3),"Primeiras 3 abas têm prioridade");
Check(!ResourcePolicy.PositionPriority(0,0),"Prioridade desativada por padrão");
Check(SiteCatalog.Normalize("https://www.youtube.com/") == "youtube.com", "Normalização de URL catálogo");
Check(SiteCatalog.FindCompletions("you").Contains("youtube.com"), "Autocompletar YouTube pelo prefixo");
Check(SiteCatalog.FindCompletions("git").Contains("github.com"), "Autocompletar GitHub pelo prefixo");
Check(SiteCatalog.FindCompletions("glo").Contains("globo.com"), "Autocompletar Globo pelo prefixo");
Check(!SiteCatalog.FindCompletions("minhapagina").Contains("minhapagina.com"), "Não sintetiza .com para termos de pesquisa avulsos");
Check(SiteCatalog.FindCompletions("minhapagina", new[] { "minhapagina.com" }).Contains("minhapagina.com"), "Autocompletar histórico/favoritos");
var primaryArea=new System.Drawing.Rectangle(0,0,1920,1040);
var leftMonitor=new System.Drawing.Rectangle(-1920,-200,1920,1080);
var leftWork=new System.Drawing.Rectangle(-1920,-160,1920,1040);
Check(WindowPlacement.Maximized(leftMonitor,leftWork)==new System.Drawing.Rectangle(0,40,1920,1040),"Maximizar no monitor negativo usa deslocamento relativo");
var rightMonitor=new System.Drawing.Rectangle(1920,100,2560,1440);
Check(WindowPlacement.Maximized(rightMonitor,new(1960,100,2520,1440))==new System.Drawing.Rectangle(40,0,2520,1440),"Barra lateral do sistema respeitada no segundo monitor");
var leftWindow=new System.Drawing.Rectangle(-1800,-120,1000,700);
Check(WindowPlacement.EnsureVisible(leftWindow,new[]{primaryArea,leftWork},primaryArea)==leftWindow,"Coordenadas negativas válidas preservadas");
var recovered=WindowPlacement.EnsureVisible(leftWindow,new[]{primaryArea},primaryArea);
Check(primaryArea.Contains(recovered),"Janela de monitor desconectado volta à área visível");
var tooLarge=WindowPlacement.EnsureVisible(new(-6000,3000,5000,3000),new[]{primaryArea},primaryArea);
Check(tooLarge==primaryArea,"Janela fora da tela limitada à área de trabalho");
var snap=new System.Drawing.Rectangle(0,0,960,1040);
Check(WindowPlacement.EnsureVisible(snap,new[]{primaryArea},primaryArea)==snap,"Encaixe de meia tela preservado");
foreach(var cursor in new[]{new System.Drawing.Point(-1500,-120),new System.Drawing.Point(2100,300),new System.Drawing.Point(0,0)})
{
    int packed=WindowPlacement.PackPoint(cursor);
    Check((short)(packed&0xffff)==cursor.X && (short)((packed>>16)&0xffff)==cursor.Y,"Arraste conserva coordenadas assinadas entre monitores");
}
Check(WindowPlacement.MaximizedClient(new(-8,-8,1936,1056),new(0,0,1920,1040))==new System.Drawing.Rectangle(0,0,1920,1040),"Maximizada remove margem nativa sem cortar topo");
Check(WindowPlacement.MaximizedClient(new(-1928,-208,1936,1096),new(-1920,-160,1920,1040))==new System.Drawing.Rectangle(-1920,-160,1920,1040),"Área interna maximizada respeita monitor negativo");
Check(WindowPlacement.MaximizedClient(primaryArea,primaryArea)==primaryArea,"Janela já alinhada não ganha margem adicional");
var restoreGate=new RestoreRefreshGate();
Check(!restoreGate.TrySchedule(false,out _),"Janela minimizada/fechada não agenda redesenho");
Check(restoreGate.TrySchedule(true,out long restoreTicket),"Ativação agenda atualização");
for(int i=0;i<50;i++)Check(!restoreGate.TrySchedule(true,out _),"Ativação e restauração compartilham um redesenho");
restoreGate.Cancel();
Check(restoreGate.TrySchedule(true,out long nextRestore),"Restaurar depois de minimizar agenda novamente");
Check(!restoreGate.TryComplete(restoreTicket,true),"Callback anterior à minimização não redesenha");
Check(restoreGate.TryComplete(nextRestore,true),"Callback atual redesenha uma vez");
Check(!restoreGate.TryComplete(nextRestore,true),"Callback repetido não redesenha novamente");
Check(restoreGate.TrySchedule(true,out long closingTicket) && !restoreGate.TryComplete(closingTicket,false),"Fechar antes do callback cancela trabalho");

// Testes de importação de favoritos de navegadores
string sampleChromiumJson = """
{
  "roots": {
    "bookmark_bar": {
      "children": [
        { "name": "Google Search", "type": "url", "url": "https://www.google.com" },
        {
          "name": "Trabalho",
          "type": "folder",
          "children": [
            { "name": "GitHub", "type": "url", "url": "https://github.com" },
            { "name": "Notion", "type": "url", "url": "https://notion.so" }
          ]
        }
      ]
    },
    "other": {
      "children": [
        { "name": "YouTube", "type": "url", "url": "https://youtube.com" }
      ]
    }
  }
}
""";
var chromiumBookmarks = BrowserImport.ParseChromiumBookmarksJson(sampleChromiumJson);
Check(chromiumBookmarks.Count == 4, "Importa favoritos Chromium incluindo pastas aninhadas");
Check(chromiumBookmarks.Any(b => b.Title == "Google Search" && b.Url == "https://www.google.com"), "Extrai favorito da raiz do Chromium");
Check(chromiumBookmarks.Any(b => b.Title == "GitHub" && b.Url == "https://github.com"), "Extrai favorito de subpasta do Chromium");
Check(chromiumBookmarks.Any(b => b.Title == "YouTube" && b.Url == "https://youtube.com"), "Extrai favorito de 'other' do Chromium");

string sampleHtmlBookmarks = """
<!DOCTYPE NETSCAPE-Bookmark-file-1>
<META HTTP-EQUIV="Content-Type" CONTENT="text/html; charset=UTF-8">
<TITLE>Bookmarks</TITLE>
<H1>Bookmarks</H1>
<DL><p>
    <DT><A HREF="https://wikipedia.org">Wikipedia &amp; Enciclopédia</A>
    <DT><A HREF="https://news.ycombinator.com">Hacker News</A>
    <DT><A HREF="javascript:void(0)">Bookmarklet Inválido</A>
</DL><p>
""";
var htmlBookmarks = BrowserImport.ParseHtmlBookmarks(sampleHtmlBookmarks);
Check(htmlBookmarks.Count == 2, "Importa favoritos HTML ignorando links javascript não-http");
Check(htmlBookmarks.Any(b => b.Title == "Wikipedia & Enciclopédia" && b.Url == "https://wikipedia.org"), "Decodifica entidades HTML como &amp; no título");
Check(htmlBookmarks.Any(b => b.Title == "Hacker News" && b.Url == "https://news.ycombinator.com"), "Extrai favorito HTML padrão");

string sampleTakeoutJson = """
{
  "Browser History": [
    { "url": "https://github.com/dotnet", "title": "Dotnet", "time_usec": 1700000000000000 },
    { "url": "https://github.com/dotnet", "title": "Dotnet Dup", "time_usec": 1699999999000000 },
    { "url": "chrome://settings", "title": "Settings", "time_usec": 1699999998000000 },
    { "url": "https://learn.microsoft.com", "title": "Learn", "time_usec": 1699999997000000 }
  ]
}
""";
var takeoutHistory = BrowserImport.ParseGoogleTakeoutHistoryJson(sampleTakeoutJson);
Check(takeoutHistory.Count == 2, "Importa histórico do Google Takeout ignorando duplicatas e URLs internas");
Check(takeoutHistory[0] == "https://github.com/dotnet" && takeoutHistory[1] == "https://learn.microsoft.com", "Preserva URLs válidas do Google Takeout");

// Testes do bloqueador de anúncios nativo
Check(AdBlocker.IsAdDomain("https://pagead2.googlesyndication.com/pagead/js/adsbygoogle.js"), "Detecta subdomínio de anúncios Google");
Check(AdBlocker.IsAdDomain("https://securepubads.g.doubleclick.net/tag/js/gpt.js"), "Detecta servidor de anúncios DoubleClick");
Check(AdBlocker.IsAdDomain("https://cdn.taboola.com/libtrc/impl.js"), "Detecta rede de anúncios Taboola");
Check(!AdBlocker.IsAdDomain("https://www.google.com/search?q=teste"), "Não bloqueia busca legítima do Google");
Check(!AdBlocker.IsAdDomain("https://www.olx.com.br/informatica"), "Não bloqueia site comum");
Check(AdBlocker.BuildPageScript(false, true) == "", "Não gera script quando bloqueador está desativado");
Check(AdBlocker.BuildPageScript(true, false).Contains("adsbygoogle") && !AdBlocker.BuildPageScript(true, false).Contains("antiAdblockPhrases"), "Gera apenas ocultação cosmética sem anti-adblock quando ignorar avisos está desativado");
Check(AdBlocker.BuildPageScript(true, true).Contains("antiAdblockPhrases"), "Inclui proteção para ignorar avisos anti-AdBlock quando ativado");

// Testes de segurança da conexão (barra de endereços)
Check(ResourcePolicy.ConnectionSecurity("https://banco.exemplo.com.br") == ConnectionSecurityKind.Https, "Classifica HTTPS como seguro");
Check(ResourcePolicy.ConnectionSecurity("http://site.exemplo.com") == ConnectionSecurityKind.InsecureHttp, "Classifica HTTP externo como não seguro");
Check(ResourcePolicy.ConnectionSecurity("http://localhost:3000") == ConnectionSecurityKind.LocalHttp, "Classifica localhost HTTP como local");
Check(ResourcePolicy.ConnectionSecurity("http://127.0.0.1:8080") == ConnectionSecurityKind.LocalHttp, "Classifica 127.0.0.1 HTTP como local");
Check(ResourcePolicy.ConnectionSecurity(null) == ConnectionSecurityKind.None, "Classifica URL nula como sem conexão");
Check(ResourcePolicy.ConnectionSecurity("javascript:alert(1)") == ConnectionSecurityKind.None, "Classifica javascript: como sem conexão");

// Testes de segurança do atualizador (repositório oficial, host confiável e SHA-256)
Check(UpdateManager.Repositories.Length == 1 && UpdateManager.Repositories[0] == "ToltalTouch/volt-browser", "Atualizador usa apenas o repositório oficial");
Check(UpdateManager.IsTrustedDownloadUrl("https://github.com/ToltalTouch/volt-browser/releases/download/v0.7.0/VOLT.exe"), "Aceita URL oficial de release do GitHub");
Check(UpdateManager.IsTrustedDownloadUrl("https://objects.githubusercontent.com/github-production-release-asset/123"), "Aceita host oficial objects.githubusercontent.com");
Check(!UpdateManager.IsTrustedDownloadUrl("https://github.com/outro-usuario/volt-browser/releases/download/v0.7.0/VOLT.exe"), "Rejeita release de repositório de terceiro");
Check(!UpdateManager.IsTrustedDownloadUrl("http://github.com/ToltalTouch/volt-browser/releases/download/v0.7.0/VOLT.exe"), "Rejeita download por HTTP não criptografado");
Check(!UpdateManager.IsTrustedDownloadUrl("https://github.com.evil.test/ToltalTouch/volt-browser/releases/download/v0.7.0/VOLT.exe"), "Rejeita domínio falsificado");
string validSha = new string('a', 64);
Check(UpdateManager.TryParseSha256("sha256:" + validSha.ToUpperInvariant(), out string parsedSha) && parsedSha == validSha, "Analisa digest SHA-256 com prefixo sha256:");
Check(UpdateManager.TryParseSha256(validSha, out parsedSha) && parsedSha == validSha, "Analisa SHA-256 puro de 64 hex");
Check(!UpdateManager.TryParseSha256("sha256:1234", out _), "Rejeita SHA-256 curto");
Check(!UpdateManager.TryParseSha256(new string('g', 64), out _), "Rejeita caracteres não hexadecimais no SHA-256");
string sampleChecksums = $"{validSha}  VOLT-Portable-v0.7.0.zip\n{new string('b', 64)} *VOLT.exe\n";
Check(UpdateManager.ExtractSha256FromChecksums(sampleChecksums, "VOLT.exe") == new string('b', 64), "Extrai SHA-256 correspondente ao asset do arquivo SHA256SUMS");
Check(UpdateManager.ExtractSha256FromChecksums(sampleChecksums, "outro.exe") is null, "Retorna null quando asset não está no SHA256SUMS");

Console.WriteLine($"{checks} verificações passaram.");
