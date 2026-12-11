# zScript engine coverage (cMUD 3.34)

Generated from the command and function tables of `src/AzMud.ZScript` by `tests/AzMud.ZScript.Tests/CoverageDocumentTests.cs`
(run the tests with `AZMUD_UPDATE_COVERAGE=1` to regenerate). Every documented command and function is listed; the
lists come from cMUD's internal syntax table (`docs/reference/zscript-commands.md`, `docs/reference/zscript-functions.md`).

Status:

- **implemented**: behaves as documented.
- **partial**: works, with the limitation given in the notes (usually a host feature that `IClientHost` does not expose).
- **n/a**: cannot exist on a cross-platform client (the notes give the reason); parsed normally, running it reports
  "#XYZ is not supported on this platform: reason" once and does nothing.
- **missing**: parsed normally; running it reports "#XYZ is not implemented yet" once and does nothing.

| | Implemented | Partial | n/a | Missing | Total |
|---|---:|---:|---:|---:|---:|
| Commands | 242 | 1 | 7 | 0 | 250 |
| Functions | 219 | 3 | 9 | 0 | 231 |

Language features (parser and interpreter) are covered by the tests in `tests/AzMud.ZScript.Tests`; see
`src/AzMud.ZScript/README.md` for the design and the documented deviations from cMUD.

## Commands

| Command | Min. abbreviation | Status | Notes (limitation or n/a reason) |
|---|---|---|---|
| #ABORT | #AB | implemented |  |
| #ACTION | #AC | implemented |  |
| #ADD | #AD | implemented |  |
| #ADDITEM | #ADDI | implemented |  |
| #ADDKEY | #ADDK | implemented |  |
| #AFK | #AFK | implemented |  |
| #ALARM | #ALA | implemented |  |
| #ALIAS | #AL | implemented |  |
| #ALL | #ALL | implemented |  |
| #BACKUP | #BA | implemented |  |
| #BEEP | #BE | implemented |  |
| #BREAK | #BR | implemented |  |
| #BUTTON | #BU | implemented |  |
| #C+ | #C+ | implemented |  |
| #C- | #C- | implemented |  |
| #CALL | #CALL | implemented |  |
| #CAPTURE | #CAP | implemented |  |
| #CASE | #CA | implemented |  |
| #CHARACTER | #CH | implemented |  |
| #CLASS | #CLA | implemented |  |
| #CLOSE | #CL | implemented |  |
| #CLR | #CLR | implemented |  |
| #CMD | #CMD | implemented |  |
| #COLOR | #CO | implemented |  |
| #COM | #COM | implemented |  |
| #CONDITION | #COND | implemented |  |
| #CONFIGURE | #CONF | implemented |  |
| #CONNECT | #CON | implemented |  |
| #CONTINUE | #CONT | implemented |  |
| #CR | #CR | implemented |  |
| #CW | #CW | implemented |  |
| #DBCLOSE | #DBC | implemented |  |
| #DBDELETE | #DBD | implemented |  |
| #DBFIRST | #DBF | implemented |  |
| #DBGET | #DBG | implemented |  |
| #DBLOAD | #DBL | implemented |  |
| #DBNEXT | #DBN | implemented |  |
| #DBOFFLINE | #DBOF | implemented |  |
| #DBONLINE | #DBON | implemented |  |
| #DBPREV | #DBPR | implemented |  |
| #DBPUT | #DBP | implemented |  |
| #DBRESET | #DBR | implemented |  |
| #DBSAVE | #DBS | implemented |  |
| #DDE | #DD | n/a | DDE (Dynamic Data Exchange) is a Windows-only inter-process protocol |
| #DEBUG | #DEB | implemented |  |
| #DEBUGFILE | #DEBUGFILE | implemented |  |
| #DEFAULT | #DEF | implemented |  |
| #DELCLASS | #DELC | implemented |  |
| #DELITEM | #DELI | implemented |  |
| #DELKEY | #DELK | implemented |  |
| #DELNITEM | #DELN | implemented |  |
| #DESCRIBE | #DES | implemented |  |
| #DIRECTION | #DIR | implemented |  |
| #DISCONNECT | #DI | implemented |  |
| #DOOR | #DOOR | implemented |  |
| #DUMP | #DUMP | implemented |  |
| #ECHO | #EC | implemented |  |
| #ECHOPROMPT | #ECHOP | implemented |  |
| #EDITOR | #ED | implemented |  |
| #ERASE | #ERA | implemented |  |
| #EVALUATE | #EVA | implemented |  |
| #EVENT | #EV | implemented |  |
| #EXECUTE | #EXE | implemented |  |
| #EXECWIN | #EXECW | implemented |  |
| #EXIT | #EXIT | implemented |  |
| #EXPAND | #EXPAND | implemented |  |
| #FILE | #FI | implemented |  |
| #FIND | #FIN | implemented |  |
| #FIRE | #FIRE | implemented |  |
| #FORALL | #FO | implemented |  |
| #FREEZE | #FR | implemented |  |
| #FTP | #FTP | n/a | not implemented in cMUD 3.34 either (its help says "Not currently implemented in CMUD") |
| #FUNCTION | #FU | implemented |  |
| #GAG | #GA | implemented |  |
| #GAGBLOCK | #GAGB | implemented |  |
| #GAGLOG | #GAGLOG | implemented |  |
| #GAGOFF | #GAGOFF | implemented |  |
| #GAGON | #GAGON | implemented |  |
| #GAGSPACE | #GAGS | implemented |  |
| #GAUGE | #GAU | implemented |  |
| #H+ | #H+ | implemented |  |
| #H- | #H- | implemented |  |
| #HELP | #HE | implemented |  |
| #HIGHLIGHT | #HI | implemented |  |
| #HISTLOAD | #HISTL | implemented |  |
| #HISTORY | #HIS | implemented |  |
| #HISTSAVE | #HISTS | implemented |  |
| #HOST | #HO | implemented |  |
| #IF | #I | implemented |  |
| #IGNORE | #IG | implemented |  |
| #IMAGE | #IM | implemented |  |
| #INPUT | #IN | implemented |  |
| #KEY | #KE | implemented |  |
| #KILLALL | #KI | implemented |  |
| #LAUNCH | #LAUNCH | implemented |  |
| #LMAP | #LM | implemented |  |
| #LOAD | #LOA | implemented |  |
| #LOCAL | #LOCAL | implemented |  |
| #LOCATION | #LOC | implemented |  |
| #LOG | #LO | implemented |  |
| #LOOK | #LOOK | implemented |  |
| #LOOP | #LOO | implemented |  |
| #LOOPDB | #LOOPDB | implemented |  |
| #LOOPVIEW | #LOOPV | implemented |  |
| #LUA | #LUA | implemented |  |
| #MAKEROOM | #MAKE | implemented |  |
| #MAKEWINDOW | #MAKEW | implemented |  |
| #MAP | #MAP | implemented |  |
| #MAPQUERY | #MAPQ | implemented |  |
| #MARK | #MA | implemented |  |
| #MATH | #MAT | implemented |  |
| #MEDIA | #ME | implemented |  |
| #MENU | #MEN | implemented |  |
| #MERGE | #MER | implemented |  |
| #MESSAGE | #MES | implemented |  |
| #MODULE | #MODULE | implemented |  |
| #MOVE | #MO | implemented |  |
| #MSS | #MSS | n/a | the Microsoft Script Control (Windows Script Host: VBScript, JScript) is a Windows-only ActiveX component; use #LUA or zScript |
| #MXP | #MXP | implemented |  |
| #MXPTRIG | #MXPTRIG | implemented |  |
| #NAME | #NA | implemented |  |
| #NEW | #NE | implemented |  |
| #NEWVAR | #NEWV | implemented |  |
| #NODEF | #NOD | implemented |  |
| #NODIR | #NODIR | implemented |  |
| #NOINPUT | #NOIN | implemented |  |
| #NOMAP | #NOMAP | implemented |  |
| #NOOP | #NO | implemented |  |
| #NOSAVE | #NOSAVE | implemented |  |
| #OK | #OK | implemented |  |
| #ONINPUT | #ONIN | implemented |  |
| #PATH | #PA | implemented |  |
| #PATHHIGH | #PATHH | implemented |  |
| #PAUSE | #PAU | implemented |  |
| #PCOL | #PCOL | implemented |  |
| #PICK | #PI | implemented |  |
| #PLAY | #PL | implemented |  |
| #PLUGIN | #PLU | n/a | not implemented in cMUD 3.34 either (its help says "Not currently implemented in CMUD"); zMUD plugins were Windows DLL/COM objects |
| #PORTAL | #POR | implemented |  |
| #PRINT | #PRINT | implemented |  |
| #PRIORITY | #PRI | implemented |  |
| #PROMPT | #PR | implemented |  |
| #PSUB | #PS | implemented |  |
| #PUEBLO | #PUEBLO | implemented |  |
| #PW | #PW | implemented |  |
| #QUERY | #QU | implemented |  |
| #QUEUE | #QUE | implemented |  |
| #RAISEEVENT | #RAISE | implemented |  |
| #READ | #REA | implemented |  |
| #RECALL | #RECALL | implemented |  |
| #RECORD | #REC | implemented |  |
| #REGEX | #REG | implemented |  |
| #RENAME | #REN | implemented |  |
| #REPEAT | #REP | implemented |  |
| #RESET | #RES | implemented |  |
| #RESULT | #RESUL | implemented |  |
| #RESUME | #RESU | implemented |  |
| #RETRACE | #RE | implemented |  |
| #RETURN | #RET | implemented |  |
| #SAVE | #SAV | implemented |  |
| #SAY | #SA | implemented |  |
| #SAYADD | #SAYA | implemented |  |
| #SAYPROMPT | #SAYP | implemented |  |
| #SCRIPT | #SCR | n/a | the Microsoft Script Control (Windows Script Host: VBScript, JScript) is a Windows-only ActiveX component; use #LUA or zScript |
| #SCROLL | #SC | implemented |  |
| #SECTION | #SECT | implemented |  |
| #SEND | #SE | implemented |  |
| #SENDGMCP | #SENDGMCP | implemented |  |
| #SENDPROMPT | #SENDP | implemented |  |
| #SENDRAW | #SENDRAW | implemented |  |
| #SENDSB | #SENDSB | implemented |  |
| #SESSION | #SES | implemented |  |
| #SET | #SET | implemented |  |
| #SETPROMPT | #SETP | implemented |  |
| #SHOW | #SH | implemented |  |
| #SHOWARR | #SHOWARR | implemented |  |
| #SHOWDB | #SHOWDB | implemented |  |
| #SHOWPROMPT | #SHOWP | implemented |  |
| #SHOWTABLE | #SHOWT | implemented |  |
| #SIGNAL | #SIG | implemented |  |
| #SLOW | #SL | implemented |  |
| #SORT | #SOR | implemented |  |
| #SQLCLOSE | #SQLCLOSE | implemented |  |
| #SQLDB | #SQLDB | implemented |  |
| #SS | #SS | n/a | the Microsoft Script Control (Windows Script Host: VBScript, JScript) is a Windows-only ActiveX component; use #LUA or zScript |
| #STATE | #STA | implemented |  |
| #STATUS | #ST | implemented |  |
| #STEP | #STE | implemented |  |
| #STOP | #STO | implemented |  |
| #STWIN | #STW | implemented |  |
| #STYLE | #STY | partial | font:name and size:n are passed to the UI for system styles only; a text run (StyledLine) has no font, so user styles apply colours and attributes |
| #SUBSTITUTE | #SU | implemented |  |
| #SUSPEND | #SUS | implemented |  |
| #SWITCH | #SW | implemented |  |
| #T+ | #T+ | implemented |  |
| #T- | #T- | implemented |  |
| #T? | #T? | implemented |  |
| #TAB | #TA | implemented |  |
| #TAG | #TAG | implemented |  |
| #TELEPORT | #TE | implemented |  |
| #TEMP | #TEMP | implemented |  |
| #TEMPVAR | #TEMPV | implemented |  |
| #TEST | #TEST | n/a | an undocumented internal cMUD developer command (no help article, no documented behaviour) |
| #THREAD | #TH | implemented |  |
| #TIMER | #TI | implemented |  |
| #TRACK | #TRA | implemented |  |
| #TRIGGER | #TR | implemented |  |
| #TSET | #TS | implemented |  |
| #TYPE | #TY | implemented |  |
| #TZERO | #TZ | implemented |  |
| #UNALIAS | #UNA | implemented |  |
| #UNBUTTON | #UNB | implemented |  |
| #UNCLASS | #UNC | implemented |  |
| #UNDIR | #UND | implemented |  |
| #UNEVENT | #UNE | implemented |  |
| #UNGAG | #UNG | implemented |  |
| #UNKEY | #UNK | implemented |  |
| #UNLOAD | #UNLOAD | implemented |  |
| #UNLOC | #UNLOC | implemented |  |
| #UNMENU | #UNM | implemented |  |
| #UNPATH | #UNPA | implemented |  |
| #UNPORTAL | #UNP | implemented |  |
| #UNSTYLE | #UNSTY | implemented |  |
| #UNTAB | #UNTA | implemented |  |
| #UNTIL | #UN | implemented |  |
| #UNTRIGGER | #UNT | implemented |  |
| #UNVAR | #UNV | implemented |  |
| #UNWATCH | #UNW | implemented |  |
| #UPDATE | #UP | implemented |  |
| #URL | #URL | implemented |  |
| #VARFUNC | #VARF | implemented |  |
| #VARIABLE | #VA | implemented |  |
| #VERBATIM | #VERB | implemented |  |
| #VERSION | #VE | implemented |  |
| #VIEW | #VI | implemented |  |
| #WAIT | #WA | implemented |  |
| #WAITFOR | #WAITFOR | implemented |  |
| #WAITSIGNAL | #WAITSIG | implemented |  |
| #WAITTHREAD | #WAITTH | implemented |  |
| #WALK | #WAL | implemented |  |
| #WATCH | #WAT | implemented |  |
| #WHILE | #WH | implemented |  |
| #WINDOW | #WIN | implemented |  |
| #WITHLOC | #WITHLOC | implemented |  |
| #WIZLIST | #WI | implemented |  |
| #WRAP | #WR | implemented |  |
| #WRITE | #WRI | implemented |  |
| #WRITELOG | #WRITELOG | implemented |  |
| #YESNO | #YE | implemented |  |
| #ZONE | #ZONE | implemented |  |

### azMUD command extensions

| Command | Notes |
|---|---|
| #ELSE | `#ELSE {cmds}` after an `#IF` |
| #ELSEIF | `#ELSEIF (cond) {cmds}` after an `#IF` |
| #GMCP | same as `#SENDGMCP` |
| #CLAUDE | `#CLAUDE [text]`: the Claude assistant's pane, with an optional message for Claude (azMUD's own) |
| #RUN |  |
| #ROOMKIND |  |
| #UNROOMKIND |  |
| #SHOWPIC |  |
| #INSERTPIC |  |
| #UNWAIT |  |
| #PKU_FULLME |  |
| #RELOADLUA | `#RELOADLUA [0|1]`: resets the Lua state (globals, require cache, Lua-made settings); re-runs onLoad unless 0 |
| #CSLOAD |  |
| #CSUNLOAD |  |
| #CSLIST |  |
| #ZAP | same as `#DISCONNECT` (zMUD) |

## Functions

| Function | Status | Notes (limitation or n/a reason) |
|---|---|---|
| %abs | implemented |  |
| %additem | implemented |  |
| %addkey | implemented |  |
| %alarm | implemented |  |
| %alias | implemented |  |
| %ansi | implemented |  |
| %array | implemented |  |
| %arrget | implemented |  |
| %arrhigh | implemented |  |
| %arrset | implemented |  |
| %ascii | implemented |  |
| %autohide | implemented |  |
| %average | implemented |  |
| %begins | implemented |  |
| %bitand | implemented |  |
| %bitnot | implemented |  |
| %bitor | implemented |  |
| %bitset | implemented |  |
| %bitshift | implemented |  |
| %bittest | implemented |  |
| %bitxor | implemented |  |
| %btncol | implemented |  |
| %btnenable | implemented |  |
| %btnimage | implemented |  |
| %case | implemented |  |
| %char | implemented |  |
| %charcomment | implemented |  |
| %charnotes | implemented |  |
| %class | implemented |  |
| %clip | implemented |  |
| %color | implemented |  |
| %colorname | implemented |  |
| %colorsyntax | implemented |  |
| %comactive | n/a | COM (OLE Automation) objects exist only on Windows |
| %comcreate | n/a | COM (OLE Automation) objects exist only on Windows |
| %comget | implemented |  |
| %comset | implemented |  |
| %concat | implemented |  |
| %copy | implemented |  |
| %count | implemented |  |
| %countlist | implemented |  |
| %crtonl | implemented |  |
| %db | implemented |  |
| %dbget | implemented |  |
| %dbitems | implemented |  |
| %dbkey | implemented |  |
| %dbkeys | implemented |  |
| %dblist | implemented |  |
| %dbmax | implemented |  |
| %dbmin | implemented |  |
| %dbvalues | implemented |  |
| %dde | n/a | DDE (Dynamic Data Exchange) is a Windows-only inter-process protocol |
| %ddeclose | n/a | DDE (Dynamic Data Exchange) is a Windows-only inter-process protocol |
| %ddemacro | n/a | DDE (Dynamic Data Exchange) is a Windows-only inter-process protocol |
| %ddeopen | n/a | DDE (Dynamic Data Exchange) is a Windows-only inter-process protocol |
| %ddepoke | n/a | DDE (Dynamic Data Exchange) is a Windows-only inter-process protocol |
| %defined | implemented |  |
| %delete | implemented |  |
| %delitem | implemented |  |
| %delkey | implemented |  |
| %delnitem | implemented |  |
| %destroom | implemented |  |
| %dice | implemented |  |
| %diceavg | implemented |  |
| %dicedev | implemented |  |
| %dicemax | implemented |  |
| %dicemin | implemented |  |
| %doorname | implemented |  |
| %dups | implemented |  |
| %ends | implemented |  |
| %eval | implemented |  |
| %exec | implemented |  |
| %exp | implemented |  |
| %expand | implemented |  |
| %expanddb | implemented |  |
| %expandlist | implemented |  |
| %filesize | implemented |  |
| %find | implemented |  |
| %float | implemented |  |
| %format | implemented |  |
| %getglobal | implemented |  |
| %grep | implemented |  |
| %gsl | n/a | GSL is Simutronics' retired proprietary protocol (current Simutronics games use their XML protocol); it is not documented, so no client can decode it |
| %handle | partial | always 0: native window handles (HWND) only exist on Windows; zMUD plugins used them and azMUD has no plugin API |
| %hexcolor | implemented |  |
| %hexnum | implemented |  |
| %hexstr | implemented |  |
| %htmldecode | implemented |  |
| %htmlencode | implemented |  |
| %iconstate | implemented |  |
| %if | implemented |  |
| %insert | implemented |  |
| %int | implemented |  |
| %inwalk | implemented |  |
| %isfloat | implemented |  |
| %iskey | implemented |  |
| %ismember | implemented |  |
| %isnumber | implemented |  |
| %isvalue | implemented |  |
| %item | implemented |  |
| %json | implemented |  |
| %lastdir | implemented |  |
| %left | implemented |  |
| %leftback | implemented |  |
| %len | implemented |  |
| %line | implemented |  |
| %list | implemented |  |
| %literal | implemented |  |
| %look | implemented |  |
| %lower | implemented |  |
| %mapfilter | implemented |  |
| %maplocked | implemented |  |
| %mapquery | implemented |  |
| %mapvnum | implemented |  |
| %match | implemented |  |
| %max | implemented |  |
| %mcp | implemented |  |
| %min | implemented |  |
| %mod | implemented |  |
| %mss | n/a | the Microsoft Script Control (VBScript, JScript) is a Windows-only ActiveX component; use #LUA or zScript |
| %nextdir | implemented |  |
| %nextroom | implemented |  |
| %nltocr | implemented |  |
| %norm | implemented |  |
| %null | implemented |  |
| %number | implemented |  |
| %numbuttons | implemented |  |
| %numitems | implemented |  |
| %numkeys | implemented |  |
| %numparam | implemented |  |
| %numrec | implemented |  |
| %numrooms | implemented |  |
| %numwords | implemented |  |
| %numzones | implemented |  |
| %packages | implemented |  |
| %param | implemented |  |
| %params | implemented |  |
| %parsemode | implemented |  |
| %parsenumbers | implemented |  |
| %pat | implemented |  |
| %pathcompress | implemented |  |
| %pathexpand | implemented |  |
| %pathfrom | implemented |  |
| %pathreverse | implemented |  |
| %pick | implemented |  |
| %pop | implemented |  |
| %portal | implemented |  |
| %portalenable | implemented |  |
| %portalenabled | implemented |  |
| %pos | implemented |  |
| %pref | implemented |  |
| %priority | implemented |  |
| %prompt | implemented |  |
| %proper | implemented |  |
| %push | implemented |  |
| %query | implemented |  |
| %quote | implemented |  |
| %quoteregex | implemented |  |
| %random | implemented |  |
| %read | implemented |  |
| %ref | implemented |  |
| %regex | implemented |  |
| %remove | implemented |  |
| %repeat | implemented |  |
| %replace | implemented |  |
| %replaceitem | implemented |  |
| %reversedir | implemented |  |
| %rgb | implemented |  |
| %right | implemented |  |
| %rightback | implemented |  |
| %roomcol | implemented |  |
| %roomcom | implemented |  |
| %roomcontents | implemented |  |
| %roomcost | implemented |  |
| %roomdesc | implemented |  |
| %roomexit | implemented |  |
| %roomflags | implemented |  |
| %roomid | implemented |  |
| %roomint | implemented |  |
| %roomkey | implemented |  |
| %roomkind | implemented |  |
| %roomlink | implemented |  |
| %roomload | implemented |  |
| %roommob | partial | obsolete since zMUD 7; no storage in .mdb or .dbm |
| %roommode | implemented |  |
| %roomname | implemented |  |
| %roomnote | implemented |  |
| %roomnum | implemented |  |
| %roomobj | partial | obsolete since zMUD 7; no storage in .mdb or .dbm |
| %roomportal | implemented |  |
| %roomvnum | implemented |  |
| %roomzone | implemented |  |
| %round | implemented |  |
| %section | implemented |  |
| %setglobal | implemented |  |
| %sort | implemented |  |
| %sql | implemented |  |
| %sqldb | implemented |  |
| %sqrt | implemented |  |
| %state | implemented |  |
| %stdev | implemented |  |
| %string | implemented |  |
| %stripansi | implemented |  |
| %stripq | implemented |  |
| %subchar | implemented |  |
| %subregex | implemented |  |
| %sum | implemented |  |
| %switch | implemented |  |
| %threadid | implemented |  |
| %threadname | implemented |  |
| %time | implemented |  |
| %trigger | implemented |  |
| %trim | implemented |  |
| %trimleft | implemented |  |
| %trimright | implemented |  |
| %upper | implemented |  |
| %url | implemented |  |
| %vartype | implemented |  |
| %viewrec | implemented |  |
| %walk | implemented |  |
| %walkactive | implemented |  |
| %walkconfirm | implemented |  |
| %walkmode | implemented |  |
| %walkroom | implemented |  |
| %window | implemented |  |
| %word | implemented |  |
| %write | implemented |  |
| %yesno | implemented |  |
| %zonename | implemented |  |
| %zonenum | implemented |  |
| %zonevnum | implemented |  |

### azMUD function extensions

| Function | Notes |
|---|---|
| %connected | azMUD extension: 1 if the session is connected |
| %cs | azMUD extension: call a function in a DLL loaded with #CSLOAD |
| %date | azMUD extension (zMUD compatibility): the date, formatted like %time (default: short date) |
| %g2u | azMUD extension: decodes a GBK byte-preserving string back to UTF-8/Unicode text |
| %reverse | azMUD extension: reverses a string |
| %roomdonotenter | Do Not Enter: paths avoid the room unless it is where they go (its cost is 2147483647); a second argument (1 or 0) sets it (Edit map) |
| %roomforceentry | Force Entry: a move into the room is accepted without waiting for its room text; a second argument (1 or 0) sets it (Edit map) |
| %roomkindcolor | a room type's colour; a second argument sets it (a colour name, #RRGGBB or a number; empty: none) (Edit map) |
| %roomkinddesc | a room type's description; a second argument sets it (Edit map) |
| %roomkindname | a room type's name (by number or name); a second argument renames it (Edit map) |
| %roomkindnum | a room type's number (-1 when there is none); a second argument renumbers it, its rooms with it (Edit map) |
| %roomkinds | the map's room types as a database variable, number=name (%db(%roomkinds(), 64) is type 64's name) |
| %roompause | Pause when speedwalking: a walk that reaches the room pauses there until #STEP; a second argument (1 or 0) sets it (Edit map) |
| %roomtype | a room's type, by number or name (the map's types, any number); a second argument sets it (Edit map). Never Force Entry or Do Not Enter |
| %trunc | azMUD extension (zMUD compatibility): same as %int |
| %u2g | azMUD extension: encodes UTF-8/Unicode text to GBK bytes as a byte-preserving string |
| %isdefined | same as `%defined` |

## Predefined variables

| Variable | Status | Notes |
|---|---|---|
| %1..%99, %0 | implemented | trigger captures, alias/event/function arguments |
| %-1..%-99 | implemented | the parsed arguments from n on, joined with single spaces (cMUD); the typed text when Parse arguments is off |
| %i, %repeatnum | implemented | innermost #LOOP/#FORALL/#REPEAT/#nnn counter; loops in calling scripts are visible |
| %j | implemented | the next outer loop counter (zMUD) |
| %key, %val | implemented | #LOOPDB |
| %cr, %lf, %crlf | implemented |  |
| %char, %pass, %host, %port | implemented | from the profile |
| %class | implemented | the default class set by #CLASS |
| %context, %module | implemented | class / top-level class of the running setting |
| %line, %trigger | implemented | the triggering line |
| %line2, %line3 | implemented | the lines received before the current one (IClientHost.RecentLines, local echoes skipped) |
| %lastcom, %lastcom2, %lastcom3 | implemented | commands sent to the MUD |
| %lastinput, %lastin2 | implemented | command lines processed |
| %secs | implemented | millisecond timer (since the engine started) |
| %ctime | implemented | seconds since the connection opened (IClientHost.ConnectedAt) |
| %version | implemented | 334 |
| %gmcp | implemented | `%gmcp.Package.Message.key` from IClientHost.GmcpData (merged by the session, case-insensitive); in GMCP triggers also `%gmcp.module`, `.package`, `.message`, `.data`, `.olddata` |
| %gmcp_errors | implemented | the raw text of GMCP messages that are not valid JSON, by package path |
| %param1..%param99, %t1..%t99 | implemented | the trigger's captures; %t numbers the captures of every state of a multi-state trigger (ScriptContext.StateCaptures) |
| %x1..%x99 | implemented | "XStart XEnd" of the captures (LineContext.GroupSpans) |
| %linecol | implemented | attribute of the first character (true colours are mapped to the nearest of the 16) |
| %window, %title, %names | implemented | the window name (#NAME, else the profile name); %names lists the open windows |
| %curwin | implemented | the window with the keyboard focus (IClientUi.ActiveWindow) |
| %windowid, %curwinid, %sessionnum | implemented | IClientUi.SessionNumber (1 without a UI) |
| %def | implemented | special characters |
| %null | implemented |  |
| %rec | implemented | the current record of the database module (with its Num field, e.g. 20eq); an empty record when there is none |
| %mxp | implemented | the attributes of the MXP tag of the running MXP trigger |
| %mud | implemented | the MXP entities defined by the MUD (IClientHost.MxpEntities) |
| %selected, %selline, %selpos, %selword, %caption | implemented | from the IClientUi selection and menu state |
| %action | implemented | the script of the last trigger |
| %ip | implemented | the first IPv4 address of a network interface that is up |
| %tick, %ioresult | implemented | tick timer seconds left; result of the last file command |
| %zmap | implemented | always 0: the external zMapper plugin (legacy) is never loaded |
| %cmud, %session | n/a | the CMUDApplication/CMUDSession COM automation objects exist only on Windows |
