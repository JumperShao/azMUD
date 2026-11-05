namespace AzMud.App.Spelling;

/// <summary>
/// cMUD's auto-correct list (Preferences › Spelling › Auto Correct): words that are replaced as they are typed on the
/// command line. cMUD's spell checker is Addictive Software's Addict 4: its settings are in <c>&lt;user&gt;_Spell.cfg</c>
/// (Auto Correct is Addict's <c>_soLiveCorrect</c>) and the user's words in <c>&lt;user&gt;.adu</c>, both in cMUD's data
/// folder; which entries Addict's own auto-correct list had is not known. azMUD keeps the list in the
/// <c>AutoCorrectList</c> preference, one <c>typo=correction</c> per line, and starts with <see cref="DefaultText"/>.
/// </summary>
public static class AutoCorrectList
{
    /// <summary>Parses the preference: one <c>typo=correction</c> (or <c>typo → correction</c>) per line; blank lines and <c>//</c> comments are skipped.</summary>
    public static IReadOnlyDictionary<string, string> Parse(string? text)
    {
        var list = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var raw in (text ?? "").Split('\n'))
        {
            var line = raw.Trim();
            if (line.Length == 0 || line.StartsWith("//", StringComparison.Ordinal)) continue;
            var arrow = line.IndexOf('→');
            var split = arrow >= 0 ? arrow : line.IndexOf('=');
            if (split <= 0) continue;
            var typo = line[..split].Trim();
            var correction = line[(split + 1)..].Trim();
            if (typo.Length == 0 || correction.Length == 0 || typo.Any(char.IsWhiteSpace)) continue;
            list[typo] = correction;
        }
        return list;
    }

    /// <summary>The value of the preference for <paramref name="list"/> (one <c>typo=correction</c> per line).</summary>
    public static string Format(IEnumerable<KeyValuePair<string, string>> list) =>
        string.Join("\n", list.Select(p => $"{p.Key}={p.Value}"));

    /// <summary>
    /// The correction for <paramref name="word"/>, or null: an entry spelled as typed first, then one in lower case. A
    /// capitalised word gets a capitalised correction (Teh → The) and a word in capitals one in capitals (TEH → THE).
    /// </summary>
    public static string? Find(IReadOnlyDictionary<string, string> list, string word)
    {
        if (word.Length == 0) return null;
        if (list.TryGetValue(word, out var exact)) return exact;
        var lower = word.ToLowerInvariant();
        if (lower == word || !list.TryGetValue(lower, out var correction)) return null;
        if (word.Length > 1 && word.All(c => !char.IsLetter(c) || char.IsUpper(c))) return correction.ToUpperInvariant();
        return char.IsUpper(word[0]) ? char.ToUpperInvariant(correction[0]) + correction[1..] : correction;
    }

    /// <summary>
    /// The list azMUD starts with: common typing slips and missing apostrophes. Slips that are also MUD commands or real
    /// words (<c>i</c>, <c>id</c>, <c>wont</c>, <c>cant</c>, <c>fro</c>) are left out.
    /// </summary>
    public const string DefaultText =
        """
        abotu=about
        acheive=achieve
        accross=across
        acomodate=accommodate
        adn=and
        agian=again
        ahve=have
        alot=a lot
        alwasy=always
        alwyas=always
        amke=make
        anohter=another
        anytihng=anything
        aroudn=around
        arent=aren't
        becasue=because
        becuase=because
        beacuse=because
        befoer=before
        beleive=believe
        beggining=beginning
        behaviuor=behaviour
        bieng=being
        cna=can
        comming=coming
        commitee=committee
        completly=completely
        couldnt=couldn't
        coudl=could
        definately=definitely
        didnt=didn't
        doesnt=doesn't
        donig=doing
        dont=don't
        enviroment=environment
        everthing=everything
        excercise=exercise
        existance=existence
        familar=familiar
        finaly=finally
        foriegn=foreign
        freind=friend
        frmo=from
        goign=going
        gonig=going
        govenment=government
        hadnt=hadn't
        hasnt=hasn't
        havent=haven't
        hte=the
        htis=this
        isnt=isn't
        iwll=will
        jsut=just
        knwo=know
        konw=know
        liek=like
        likly=likely
        mkae=make
        mroe=more
        mysefl=myself
        naer=near
        necesary=necessary
        neccessary=necessary
        nkow=know
        noticable=noticeable
        nto=not
        occured=occurred
        occurence=occurrence
        ohter=other
        omre=more
        onyl=only
        otehr=other
        peopel=people
        pleae=please
        posible=possible
        probaly=probably
        recieve=receive
        recieved=received
        reccomend=recommend
        rememebr=remember
        realy=really
        reallly=really
        seperate=separate
        shoudl=should
        shouldnt=shouldn't
        somthing=something
        soem=some
        succesful=successful
        suprise=surprise
        taht=that
        teh=the
        tehre=there
        thats=that's
        theyre=they're
        thier=their
        thign=thing
        thigns=things
        thikn=think
        thsi=this
        tihs=this
        tommorow=tomorrow
        tomorow=tomorrow
        truely=truly
        tyhat=that
        untill=until
        wasnt=wasn't
        wehn=when
        whcih=which
        wierd=weird
        wiht=with
        woudl=would
        wouldnt=wouldn't
        wrod=word
        yoru=your
        youre=you're
        yuo=you
        """;
}
