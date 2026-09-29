# zScript engine coverage (cMUD 3.34)

Generated from the command and function tables of `src/AMud.ZScript` by `tests/AMud.ZScript.Tests/CoverageDocumentTests.cs`
(run the tests with `AMUD_UPDATE_COVERAGE=1` to regenerate). Every documented command and function is listed; the
lists come from cMUD's internal syntax table (`docs/reference/zscript-commands.md`, `docs/reference/zscript-functions.md`).

Status:

- **implemented**: behaves as documented.
- **partial**: works, with the limitation given in the notes (usually a host feature that `IClientHost` does not expose).
- **missing**: parsed normally; running it reports "#XYZ is not implemented yet" once and does nothing.

| | Implemented | Partial | Missing | Total |
|---|---:|---:|---:|---:|
| Commands | 119 | 58 | 73 | 250 |
| Functions | 134 | 44 | 53 | 231 |

Language features (parser and interpreter) are covered by the tests in `tests/AMud.ZScript.Tests`; see
`src/AMud.ZScript/README.md` for the design and the documented deviations from cMUD.

## Commands

| Command | Min. abbreviation | Status | Notes |
|---|---|---|---|
| #ABORT | #AB | implemented |  |
| #ACTION | #AC | implemented |  |
| #ADD | #AD | implemented |  |
| #ADDITEM | #ADDI | implemented |  |
| #ADDKEY | #ADDK | implemented |  |
| #AFK | #AFK | missing | needs a UI dialog |
| #ALARM | #ALA | implemented |  |
| #ALIAS | #AL | implemented |  |
| #ALL | #ALL | partial | runs the commands in the current session only |
| #BACKUP | #BA | implemented |  |
| #BEEP | #BE | implemented |  |
| #BREAK | #BR | implemented |  |
| #BUTTON | #BU | partial | defines push/toggle buttons (id, caption, commands) or clicks one; the full export form is not supported |
| #C+ | #C+ | partial | captured lines are sent with the aMUD.WindowText event |
| #C- | #C- | implemented |  |
| #CALL | #CALL | implemented |  |
| #CAPTURE | #CAP | partial | captures the current line only |
| #CASE | #CA | implemented |  |
| #CHARACTER | #CH | implemented |  |
| #CLASS | #CLA | partial | the 'remove', 'hidden' and 'menu' class options are not modelled |
| #CLOSE | #CL | partial | window names are ignored (one window per session) |
| #CLR | #CLR | implemented |  |
| #CMD | #CMD | partial | raises the aMUD.UiCommand event |
| #COLOR | #CO | implemented |  |
| #COM | #COM | missing | COM is Windows-only |
| #CONDITION | #COND | implemented |  |
| #CONFIGURE | #CONF | missing | no mapper configuration files |
| #CONNECT | #CON | implemented |  |
| #CONTINUE | #CONT | implemented |  |
| #CR | #CR | implemented |  |
| #CW | #CW | implemented |  |
| #DBCLOSE | #DBC | missing | the cMUD database module is not implemented |
| #DBDELETE | #DBD | missing | the cMUD database module is not implemented |
| #DBFIRST | #DBF | missing | the cMUD database module is not implemented |
| #DBGET | #DBG | missing | the cMUD database module is not implemented |
| #DBLOAD | #DBL | missing | the cMUD database module is not implemented |
| #DBNEXT | #DBN | missing | the cMUD database module is not implemented |
| #DBOFFLINE | #DBOF | missing | the cMUD database module is not implemented |
| #DBONLINE | #DBON | missing | the cMUD database module is not implemented |
| #DBPREV | #DBPR | missing | the cMUD database module is not implemented |
| #DBPUT | #DBP | missing | the cMUD database module is not implemented |
| #DBRESET | #DBR | missing | the cMUD database module is not implemented |
| #DBSAVE | #DBS | missing | the cMUD database module is not implemented |
| #DDE | #DD | missing | DDE is Windows-only |
| #DEBUG | #DEB | partial | raises the aMUD.Debug event (there is no script debugger) |
| #DEBUGFILE | #DEBUGFILE | missing | no raw debug files |
| #DEFAULT | #DEF | partial | the history, focus, map-direction and class characters are not configurable |
| #DELCLASS | #DELC | implemented |  |
| #DELITEM | #DELI | implemented |  |
| #DELKEY | #DELK | implemented |  |
| #DELNITEM | #DELN | implemented |  |
| #DESCRIBE | #DES | implemented |  |
| #DIRECTION | #DIR | partial | directions are stored in the profile options, not as settings |
| #DISCONNECT | #DI | implemented |  |
| #DOOR | #DOOR | missing | IMapService cannot edit exits |
| #DUMP | #DUMP | implemented |  |
| #ECHO | #EC | implemented |  |
| #ECHOPROMPT | #ECHOP | partial | shown as a complete line (no partial-line output in IClientHost) |
| #EDITOR | #ED | missing | needs the UI |
| #ERASE | #ERA | implemented |  |
| #EVALUATE | #EVA | implemented |  |
| #EVENT | #EV | implemented |  |
| #EXECUTE | #EXE | implemented |  |
| #EXECWIN | #EXECW | partial | aMUD has one window per session: the commands run in the current one |
| #EXIT | #EXIT | implemented |  |
| #EXPAND | #EXPAND | implemented |  |
| #FILE | #FI | partial | files are confined to ZScriptOptions.DataDirectory |
| #FIND | #FIN | missing | the mapper reads rooms itself; the database module is not implemented |
| #FIRE | #FIRE | partial | single-state triggers are matched by the engine; multi-state triggers are not advanced |
| #FORALL | #FO | implemented |  |
| #FREEZE | #FR | missing | needs the UI |
| #FTP | #FTP | missing | not implemented in cMUD either |
| #FUNCTION | #FU | implemented |  |
| #GAG | #GA | partial | a line count gags only the current line |
| #GAGBLOCK | #GAGB | partial | implemented with an internal trigger; the blank line that ends the block is shown |
| #GAGLOG | #GAGLOG | missing | needs host support for excluding lines from the log |
| #GAGOFF | #GAGOFF | partial | implemented with an internal trigger |
| #GAGON | #GAGON | partial | implemented with an internal trigger |
| #GAGSPACE | #GAGS | partial | the following blank lines are not gagged |
| #GAUGE | #GAU | implemented |  |
| #H+ | #H+ | missing | command history is in the UI |
| #H- | #H- | missing | command history is in the UI |
| #HELP | #HE | partial | shows the command syntax from the command table |
| #HIGHLIGHT | #HI | implemented |  |
| #HISTLOAD | #HISTL | missing | command history is in the UI |
| #HISTORY | #HIS | missing | command history is in the UI |
| #HISTSAVE | #HISTS | missing | command history is in the UI |
| #HOST | #HO | implemented |  |
| #IF | #I | implemented |  |
| #IGNORE | #IG | missing | needs host support to suspend trigger processing |
| #IMAGE | #IM | missing | needs the UI |
| #INPUT | #IN | partial | raises the aMUD.CommandLine event |
| #KEY | #KE | partial | the append/nosend/chain options are not modelled by macros |
| #KILLALL | #KI | partial | removes every setting in the profile |
| #LAUNCH | #LAUNCH | missing | launching programs is not allowed from scripts |
| #LMAP | #LM | implemented |  |
| #LOAD | #LOA | missing | packages are loaded by the application |
| #LOCAL | #LOCAL | implemented |  |
| #LOCATION | #LOC | missing | IMapService has no location markers |
| #LOG | #LO | partial | raises the aMUD.Log event for the host's logger |
| #LOOK | #LOOK | missing | the mapper reads rooms itself |
| #LOOP | #LOO | implemented |  |
| #LOOPDB | #LOOPDB | implemented |  |
| #LOOPVIEW | #LOOPV | missing | the cMUD database module is not implemented |
| #LUA | #LUA | implemented |  |
| #MAKEROOM | #MAKE | missing | IMapService cannot create rooms |
| #MAKEWINDOW | #MAKEW | missing | needs the UI |
| #MAP | #MAP | partial | tells the mapper about the move (IMapService.NotifyMove) and records it in the current path |
| #MAPQUERY | #MAPQ | partial | results are listed in the output (see %mapquery for the supported SQL) |
| #MARK | #MA | implemented |  |
| #MATH | #MAT | implemented |  |
| #MEDIA | #ME | missing | no media player |
| #MENU | #MEN | missing | aMUD has no speed-menu settings yet |
| #MERGE | #MER | missing | IMapService cannot merge rooms |
| #MESSAGE | #MES | partial | raises the aMUD.Message event for the UI |
| #MODULE | #MODULE | partial | modules are top-level class folders with the Module flag |
| #MOVE | #MO | partial | uses IMapService.NotifyMove |
| #MSS | #MSS | missing | Windows Script Host is not available |
| #MXP | #MXP | implemented |  |
| #MXPTRIG | #MXPTRIG | implemented |  |
| #NAME | #NA | missing | needs the UI |
| #NEW | #NE | missing | the cMUD database module is not implemented |
| #NEWVAR | #NEWV | implemented |  |
| #NODEF | #NOD | implemented |  |
| #NODIR | #NODIR | partial | removes only the last queued move (IMapService has no 'clear queue') |
| #NOINPUT | #NOIN | implemented |  |
| #NOMAP | #NOMAP | partial | raises the aMUD.MapIgnoreLine event for the mapper |
| #NOOP | #NO | implemented |  |
| #NOSAVE | #NOSAVE | partial | variables only (sets UseDefault) |
| #OK | #OK | partial | slow walking only: the next step is sent on #OK (not on the prompt) |
| #ONINPUT | #ONIN | implemented |  |
| #PATH | #PA | implemented |  |
| #PATHHIGH | #PATHH | missing | IMapService cannot highlight paths |
| #PAUSE | #PAU | implemented |  |
| #PCOL | #PCOL | partial | only the current line (YStart/YEnd are ignored) |
| #PICK | #PI | missing | needs a UI dialog |
| #PLAY | #PL | implemented |  |
| #PLUGIN | #PLU | missing | not implemented in cMUD either |
| #PORTAL | #POR | missing | IMapService has no portals |
| #PRINT | #PRINT | implemented |  |
| #PRIORITY | #PRI | partial | runs its commands; the zMUD 'block incoming text' effect is not needed |
| #PROMPT | #PR | missing | needs a UI dialog |
| #PSUB | #PS | partial | only the current line (YStart/YEnd are ignored) |
| #PUEBLO | #PUEBLO | missing | Pueblo is not supported |
| #PW | #PW | implemented |  |
| #QUERY | #QU | missing | the cMUD database module is not implemented |
| #QUEUE | #QUE | missing | IMapService has no direction queue access |
| #RAISEEVENT | #RAISE | implemented |  |
| #READ | #REA | partial | files are confined to ZScriptOptions.DataDirectory |
| #RECALL | #RECALL | missing | IMapService has no recall room |
| #RECORD | #REC | implemented |  |
| #REGEX | #REG | implemented |  |
| #RENAME | #REN | implemented |  |
| #REPEAT | #REP | implemented |  |
| #RESET | #RES | implemented |  |
| #RESULT | #RESUL | implemented |  |
| #RESUME | #RESU | implemented |  |
| #RETRACE | #RE | implemented |  |
| #RETURN | #RET | implemented |  |
| #SAVE | #SAV | partial | raises the aMUD.Save event |
| #SAY | #SA | implemented |  |
| #SAYADD | #SAYA | implemented |  |
| #SAYPROMPT | #SAYP | partial | shown as a complete line (no partial-line output in IClientHost) |
| #SCRIPT | #SCR | missing | Windows Script Host is not available |
| #SCROLL | #SC | missing | needs the scrollback |
| #SECTION | #SECT | partial | scripts run on one thread, so a section never blocks |
| #SEND | #SE | implemented |  |
| #SENDGMCP | #SENDGMCP | implemented |  |
| #SENDPROMPT | #SENDP | implemented |  |
| #SENDRAW | #SENDRAW | implemented |  |
| #SENDSB | #SENDSB | missing | IClientHost has no telnet subnegotiation API |
| #SESSION | #SES | partial | connects the current session to a host and port; new windows are not opened |
| #SET | #SET | implemented |  |
| #SETPROMPT | #SETP | implemented |  |
| #SHOW | #SH | implemented |  |
| #SHOWARR | #SHOWARR | partial | arrays are string lists (0-based in the %arr functions) |
| #SHOWDB | #SHOWDB | implemented |  |
| #SHOWPROMPT | #SHOWP | partial | processed as a complete line |
| #SHOWTABLE | #SHOWT | implemented |  |
| #SIGNAL | #SIG | implemented |  |
| #SLOW | #SL | implemented |  |
| #SORT | #SOR | partial | the sorted flag is kept for the session only |
| #SQLCLOSE | #SQLCLOSE | missing | SQL connections are not implemented |
| #SQLDB | #SQLDB | missing | SQL connections are not implemented |
| #SS | #SS | missing | Windows Script Host is not available |
| #STATE | #STA | implemented |  |
| #STATUS | #ST | partial | stored as a status bar item and shown with IClientHost.SetStatus |
| #STEP | #STE | implemented |  |
| #STOP | #STO | implemented |  |
| #STWIN | #STW | partial | stored as the status bar item "stwin" and shown with IClientHost.SetStatus |
| #STYLE | #STY | partial | fore/back/bold/italic/underline; fonts and sizes are ignored; numbered system styles are not supported |
| #SUBSTITUTE | #SU | implemented |  |
| #SUSPEND | #SUS | implemented |  |
| #SWITCH | #SW | implemented |  |
| #T+ | #T+ | implemented |  |
| #T- | #T- | implemented |  |
| #T? | #T? | implemented |  |
| #TAB | #TA | missing | tab-completion words are handled by the UI |
| #TAG | #TAG | partial | raises the aMUD.MapTag event for the mapper |
| #TELEPORT | #TE | partial | zones are not used to disambiguate rooms |
| #TEMP | #TEMP | implemented |  |
| #TEMPVAR | #TEMPV | partial | marked UseDefault (not saved); the value is also reset to the default when the profile is reloaded |
| #TEST | #TEST | missing | internal cMUD command |
| #THREAD | #TH | partial | threads are cooperative: they run on the script thread and interleave only at waits |
| #TIMER | #TI | implemented |  |
| #TRACK | #TRA | missing | IMapService has no location markers |
| #TRIGGER | #TR | implemented |  |
| #TSET | #TS | partial | without a value the countdown restarts (the interval is not re-measured) |
| #TYPE | #TY | implemented |  |
| #TZERO | #TZ | implemented |  |
| #UNALIAS | #UNA | implemented |  |
| #UNBUTTON | #UNB | implemented |  |
| #UNCLASS | #UNC | implemented |  |
| #UNDIR | #UND | implemented |  |
| #UNEVENT | #UNE | implemented |  |
| #UNGAG | #UNG | implemented |  |
| #UNKEY | #UNK | implemented |  |
| #UNLOAD | #UNLOAD | missing | packages are loaded by the application |
| #UNLOC | #UNLOC | missing | IMapService has no location markers |
| #UNMENU | #UNM | missing | aMUD has no speed-menu settings yet |
| #UNPATH | #UNPA | implemented |  |
| #UNPORTAL | #UNP | missing | IMapService has no portals |
| #UNSTYLE | #UNSTY | implemented |  |
| #UNTAB | #UNTA | missing | tab-completion words are handled by the UI |
| #UNTIL | #UN | implemented |  |
| #UNTRIGGER | #UNT | implemented |  |
| #UNVAR | #UNV | implemented |  |
| #UNWATCH | #UNW | missing | no script debugger |
| #UPDATE | #UP | implemented |  |
| #URL | #URL | partial | raises the aMUD.OpenUrl event |
| #VARFUNC | #VARF | implemented |  |
| #VARIABLE | #VA | implemented |  |
| #VERBATIM | #VERB | implemented |  |
| #VERSION | #VE | implemented |  |
| #VIEW | #VI | missing | the cMUD database module is not implemented |
| #WAIT | #WA | implemented |  |
| #WAITFOR | #WAITFOR | partial | implemented with a temporary trigger; captures of the awaited line are not passed to the script |
| #WAITSIGNAL | #WAITSIG | implemented |  |
| #WAITTHREAD | #WAITTH | partial | waits for the thread to finish; the 'suspend' flag is not supported |
| #WALK | #WAL | partial | fast walk only; zones are not used to disambiguate rooms |
| #WATCH | #WAT | missing | no script debugger |
| #WHILE | #WH | implemented |  |
| #WINDOW | #WIN | partial | raises the aMUD.WindowText event (window name, text) |
| #WITHLOC | #WITHLOC | missing | IMapService has no location markers |
| #WIZLIST | #WI | implemented |  |
| #WRAP | #WR | missing | word wrap is a UI preference |
| #WRITE | #WRI | implemented |  |
| #WRITELOG | #WRITELOG | partial | raises the aMUD.WriteLog event for the host's logger |
| #YESNO | #YE | missing | needs a UI dialog |
| #ZONE | #ZONE | missing | IMapService has no zones API |

### aMUD command extensions

| Command | Notes |
|---|---|
| #ELSE | `#ELSE {cmds}` after an `#IF` |
| #ELSEIF | `#ELSEIF (cond) {cmds}` after an `#IF` |
| #GMCP | same as `#SENDGMCP` |
| #ZAP | same as `#DISCONNECT` (zMUD) |

## Functions

| Function | Status | Notes |
|---|---|---|
| %abs | implemented |  |
| %additem | implemented |  |
| %addkey | implemented |  |
| %alarm | implemented |  |
| %alias | implemented |  |
| %ansi | implemented |  |
| %array | partial | arrays are string lists |
| %arrget | partial | arrays are string lists |
| %arrhigh | partial | arrays are string lists |
| %arrset | partial | arrays are string lists |
| %ascii | implemented |  |
| %autohide | missing | needs the UI |
| %average | missing | the cMUD database module is not implemented |
| %begins | implemented |  |
| %bitand | implemented |  |
| %bitnot | implemented |  |
| %bitor | implemented |  |
| %bitset | implemented |  |
| %bitshift | implemented |  |
| %bittest | implemented |  |
| %bitxor | implemented |  |
| %btncol | missing | button colours are drawn by the UI |
| %btnenable | implemented |  |
| %btnimage | missing | needs the UI |
| %case | implemented |  |
| %char | implemented |  |
| %charcomment | partial | stored in the profile options |
| %charnotes | partial | stored in the profile options |
| %class | implemented |  |
| %clip | missing | needs clipboard access |
| %color | implemented |  |
| %colorname | implemented |  |
| %colorsyntax | missing | no colour syntax preference |
| %comactive | missing | COM is Windows-only |
| %comcreate | missing | COM is Windows-only |
| %comget | missing | COM is Windows-only |
| %comset | missing | COM is Windows-only |
| %concat | implemented |  |
| %copy | implemented |  |
| %count | missing | the cMUD database module is not implemented |
| %countlist | implemented |  |
| %crtonl | implemented |  |
| %db | implemented |  |
| %dbget | missing | the cMUD database module is not implemented |
| %dbitems | implemented |  |
| %dbkey | implemented |  |
| %dbkeys | implemented |  |
| %dblist | missing | the cMUD database module is not implemented |
| %dbmax | missing | the cMUD database module is not implemented |
| %dbmin | missing | the cMUD database module is not implemented |
| %dbvalues | implemented |  |
| %dde | missing | DDE is Windows-only |
| %ddeclose | missing | DDE is Windows-only |
| %ddemacro | missing | DDE is Windows-only |
| %ddeopen | missing | DDE is Windows-only |
| %ddepoke | missing | DDE is Windows-only |
| %defined | implemented |  |
| %delete | implemented |  |
| %delitem | implemented |  |
| %delkey | implemented |  |
| %delnitem | implemented |  |
| %destroom | missing | not available through IMapService |
| %dice | implemented |  |
| %diceavg | implemented |  |
| %dicedev | implemented |  |
| %dicemax | implemented |  |
| %dicemin | implemented |  |
| %doorname | partial | door names are not stored by IMapService; the exit command is returned for doors |
| %dups | implemented |  |
| %ends | implemented |  |
| %eval | implemented |  |
| %exec | implemented |  |
| %exp | missing | sub-expression history is not kept |
| %expand | partial | the level argument is ignored (always one full expansion) |
| %expanddb | implemented |  |
| %expandlist | implemented |  |
| %filesize | implemented |  |
| %find | missing | the cMUD database module is not implemented |
| %float | implemented |  |
| %format | implemented |  |
| %getglobal | partial | kept in memory for the application's lifetime (no INI file) |
| %grep | implemented |  |
| %gsl | missing | GSL is not supported |
| %handle | missing | no window handles |
| %hexcolor | implemented |  |
| %hexnum | implemented |  |
| %hexstr | implemented |  |
| %htmldecode | implemented |  |
| %htmlencode | implemented |  |
| %iconstate | missing | needs the UI |
| %if | implemented |  |
| %insert | implemented |  |
| %int | implemented |  |
| %inwalk | partial | slow walks only |
| %isfloat | implemented |  |
| %iskey | implemented |  |
| %ismember | implemented |  |
| %isnumber | implemented |  |
| %isvalue | implemented |  |
| %item | implemented |  |
| %json | implemented |  |
| %lastdir | missing | not available through IMapService |
| %left | implemented |  |
| %leftback | implemented |  |
| %len | implemented |  |
| %line | partial | only lines seen by triggers are remembered |
| %list | implemented |  |
| %literal | implemented |  |
| %look | missing | not available through IMapService |
| %lower | implemented |  |
| %mapfilter | missing | not available through IMapService |
| %maplocked | missing | not available through IMapService |
| %mapquery | partial | a subset of SQL (AND/OR/NOT, LIKE, comparisons on Name, Desc, ZoneID, room id, IDName, Notes and room properties) |
| %mapvnum | partial | room keys and vnums are the same number in IMapService |
| %match | implemented |  |
| %max | implemented |  |
| %mcp | missing | MCP is not supported |
| %min | implemented |  |
| %mod | implemented |  |
| %mss | missing | Windows Script Host is not available |
| %nextdir | partial | slow walks only |
| %nextroom | missing | not available through IMapService |
| %nltocr | implemented |  |
| %norm | implemented |  |
| %null | implemented |  |
| %number | implemented |  |
| %numbuttons | implemented |  |
| %numitems | implemented |  |
| %numkeys | implemented |  |
| %numparam | implemented |  |
| %numrec | missing | the cMUD database module is not implemented |
| %numrooms | partial | counts IMapService.FindRooms("") |
| %numwords | implemented |  |
| %numzones | missing | not available through IMapService |
| %packages | missing | packages are managed by the application |
| %param | implemented |  |
| %params | implemented |  |
| %parsemode | missing | not available through IMapService |
| %parsenumbers | implemented |  |
| %pat | implemented |  |
| %pathcompress | implemented |  |
| %pathexpand | implemented |  |
| %pathfrom | implemented |  |
| %pathreverse | implemented |  |
| %pick | missing | needs a UI dialog |
| %pop | implemented |  |
| %portal | missing | not available through IMapService |
| %portalenable | missing | not available through IMapService |
| %portalenabled | missing | not available through IMapService |
| %pos | implemented |  |
| %pref | partial | preferences are stored in the profile options and have no effect |
| %priority | implemented |  |
| %prompt | missing | needs a UI dialog |
| %proper | implemented |  |
| %push | implemented |  |
| %query | missing | the cMUD database module is not implemented |
| %quote | implemented |  |
| %quoteregex | implemented |  |
| %random | implemented |  |
| %read | implemented |  |
| %ref | partial | returns a copy of the value, not a live reference |
| %regex | implemented |  |
| %remove | implemented |  |
| %repeat | implemented |  |
| %replace | implemented |  |
| %replaceitem | implemented |  |
| %reversedir | implemented |  |
| %rgb | implemented |  |
| %right | implemented |  |
| %rightback | implemented |  |
| %roomcol | partial | stored as a room property through IMapService |
| %roomcom | partial | stored as a room property through IMapService |
| %roomcontents | partial | stored as a room property through IMapService |
| %roomcost | partial | stored as a room property through IMapService |
| %roomdesc | partial | reads RoomInfo; setting stores a room property through IMapService.SetRoomProperty |
| %roomexit | implemented |  |
| %roomflags | partial | stored as a room property through IMapService |
| %roomid | partial | reads RoomInfo; setting stores a room property through IMapService.SetRoomProperty |
| %roomint | partial | stored as a room property through IMapService |
| %roomkey | partial | room keys and vnums are the same number in IMapService |
| %roomkind | partial | stored as a room property through IMapService |
| %roomlink | missing | not available through IMapService |
| %roomload | partial | stored as a room property through IMapService |
| %roommob | partial | stored as a room property through IMapService |
| %roommode | partial | room keys and vnums are the same number in IMapService, so the mode has no effect |
| %roomname | partial | reads RoomInfo; setting stores a room property through IMapService.SetRoomProperty |
| %roomnote | partial | reads RoomInfo; setting stores a room property through IMapService.SetRoomProperty |
| %roomnum | partial | room keys and vnums are the same number in IMapService |
| %roomobj | partial | stored as a room property through IMapService |
| %roomportal | missing | not available through IMapService |
| %roomvnum | partial | room keys and vnums are the same number in IMapService |
| %roomzone | implemented |  |
| %round | implemented |  |
| %section | implemented |  |
| %setglobal | partial | kept in memory for the application's lifetime (no INI file) |
| %sort | implemented |  |
| %sql | missing | SQL connections are not implemented |
| %sqldb | missing | SQL connections are not implemented |
| %sqrt | implemented |  |
| %state | implemented |  |
| %stdev | missing | the cMUD database module is not implemented |
| %string | implemented |  |
| %stripansi | implemented |  |
| %stripq | implemented |  |
| %subchar | implemented |  |
| %subregex | partial | the advanced (?MEMBER)/(?LIST)/(?INSTANCE) substitutions are not supported |
| %sum | partial | sums the items of a string list (the database-column form is not supported) |
| %switch | implemented |  |
| %threadid | implemented |  |
| %threadname | implemented |  |
| %time | implemented |  |
| %trigger | implemented |  |
| %trim | implemented |  |
| %trimleft | implemented |  |
| %trimright | implemented |  |
| %upper | implemented |  |
| %url | missing | HTTP objects are not implemented |
| %vartype | implemented |  |
| %viewrec | missing | the cMUD database module is not implemented |
| %walk | implemented |  |
| %walkactive | partial | slow walks only |
| %walkconfirm | partial | slow walks only |
| %walkmode | partial | reports slow (2) while #SLOW is active, else fast (0) |
| %walkroom | missing | not available through IMapService |
| %window | partial | aMUD has one window per session |
| %word | implemented |  |
| %write | implemented |  |
| %yesno | missing | needs a UI dialog |
| %zonename | partial | only the current room's zone is known |
| %zonenum | partial | only the current room's zone is known |
| %zonevnum | missing | not available through IMapService |

### aMUD function extensions

| Function | Notes |
|---|---|
| %connected | aMUD extension: 1 if the session is connected |
| %date | aMUD extension (zMUD compatibility): the date, formatted like %time (default: short date) |
| %reverse | aMUD extension: reverses a string |
| %trunc | aMUD extension (zMUD compatibility): same as %int |
| %isdefined | same as `%defined` |

## Predefined variables

| Variable | Status | Notes |
|---|---|---|
| %1..%99, %0 | implemented | trigger captures, alias/event/function arguments |
| %-1..%-99 | implemented | rest of the arguments with the original spacing (aliases) |
| %i, %repeatnum | implemented | innermost #LOOP/#FORALL/#REPEAT/#nnn counter; loops in calling scripts are visible |
| %j | implemented | the next outer loop counter (zMUD) |
| %key, %val | implemented | #LOOPDB |
| %cr, %lf, %crlf | implemented |  |
| %char, %pass, %host, %port | implemented | from the profile |
| %class | implemented | the default class set by #CLASS |
| %context, %module | implemented | class / top-level class of the running setting |
| %line, %trigger | implemented | the triggering line |
| %line2, %line3 | partial | only lines that reached a trigger script are remembered |
| %lastcom, %lastcom2, %lastcom3 | implemented | commands sent to the MUD |
| %lastinput, %lastin2 | implemented | command lines processed |
| %secs | implemented | millisecond timer (since the engine started) |
| %ctime | partial | seconds since the engine first saw the session connected |
| %version | implemented | 334 |
| %gmcp | implemented | `%gmcp.Package.Message.key` from IClientHost.GmcpData |
| %param1..%param99, %t1..%t99 | partial | the current state's captures (no access to other trigger states) |
| %x1..%x99 | partial | positions found by searching the capture text in the line |
| %linecol | partial | colour of the first character when it is one of the 16 colours |
| %window, %curwin, %title, %names | partial | the profile name (one window per session) |
| %windowid, %curwinid, %sessionnum | partial | always 1 |
| %def | implemented | special characters |
| %null | implemented |  |
| %mxp, %mud, %rec, %gmcp_errors | partial | empty tables (no MXP entities or database module) |
| %selected, %selline, %selpos, %selword, %caption, %action, %ip, %tick, %zmap, %cmud, %session, %ioresult | partial | empty or 0 (UI/COM features) |
