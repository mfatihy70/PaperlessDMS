namespace Paperless.Infrastructure.Search;

/// <summary>Benannte Grenzen und feste Einstellungen des bestehenden Suchablaufs.</summary>
internal static class SearchLimits
{
    /// <summary>100 fehlgeschlagene Einträge pro Prüfung begrenzen die Datenbankarbeit beim Wiederanlauf.</summary>
    internal const int MaxRecoveryBatchSize = 100;
    /// <summary>200 Zeichen liefern einen kurzen Trefferkontext statt ganzer Dokumentabschnitte.</summary>
    internal const int HighlightFragmentCharacters = 200;
    /// <summary>500 Zeichen begrenzen auch Anbieterfragmente, die länger als gewünscht ausfallen.</summary>
    internal const int MaxSnippetCharacters = 500;
    /// <summary>25 Schreibvarianten halten die fehlertolerante Suche begrenzt; ein pragmatischer Startwert ohne Messanspruch.</summary>
    internal const int MaxFuzzyExpansions = 25;
    /// <summary>Der erste Buchstabe muss stimmen, damit die Fehlertoleranz nicht zu viele fremde Begriffe einbezieht.</summary>
    internal const int ExactFuzzyPrefixCharacters = 1;
    /// <summary>Titel erhalten dreifaches Gewicht, da sie das Dokument knapp beschreiben. Die Gewichtung ist eine Projektentscheidung, kein gemessener Optimalwert.</summary>
    internal const string TitleSearchField = "title^3";
    /// <summary>Dateinamen erhalten doppeltes Gewicht und liegen damit zwischen Titel und normal gewichtetem Inhalt.</summary>
    internal const string FileNameSearchField = "fileName^2";
    /// <summary>Ein Teilindex genügt für den lokalen Einzelserver und vermeidet zusätzliche Aufteilung.</summary>
    internal const int PrimaryShardCount = 1;
    /// <summary>Der vorhandene lokale Einzelserver hat keinen zweiten Knoten für eine Replik; daher null zusätzliche Kopien.</summary>
    internal const int ReplicaCount = 0;
    /// <summary>Version 1 kennzeichnet das bestehende Indexformat und darf nur mit geplantem Formatwechsel erhöht werden.</summary>
    internal const int IndexSchemaVersion = 1;
    /// <summary>Ein einziger Katalogeintrag merkt sich den aktuellen Index; die ID 1 ist dessen feste Kennung.</summary>
    internal const int CatalogRowId = 1;
    /// <summary>128 Zeichen reichen für die erwartete technische Indexkennung aus der Anbieterantwort.</summary>
    internal const int MaxIndexIdentityCharacters = 128;
    /// <summary>Zwei MiB begrenzen eine Suchantwort mit höchstens 100 kurzen Treffern und Metadaten großzügig.</summary>
    internal const long MaxResponseBytes = 2 * 1024 * 1024;
    /// <summary>Ein eigener hoher Schlüsselbereich trennt Dokument-Indexsperren von der globalen Neuaufbausperre; die konkrete Zahl ist frei gewählt.</summary>
    internal const long DocumentLockKeyBase = 7_000_000_000_000_000_000L;
    /// <summary>Separater Schlüssel für einen vollständigen Neuaufbau. Er liegt außerhalb des gesamten Dokument-ID-Bereichs.</summary>
    internal const long ReindexLockKey = 8_000_000_000_000_000_000L;
}
