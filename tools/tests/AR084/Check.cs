using System;
using System.IO;
class Check {
    public static void Main(){
        string text=File.ReadAllText("tools/tests/AR084/Suppliers.html");
        string clean=NORMNarrativeBlocks.Sanitize(text);
        if(clean!=NORMNarrativeBlocks.Sanitize(clean) || !clean.Contains("“") || !clean.Contains("<u>") || clean.Contains("style="))throw new Exception("Round trip");
        string large=String.Concat(System.Linq.Enumerable.Repeat(clean,9));
        if(large.Length<=4000 || NORMNarrativeBlocks.Sanitize(large)!=large)throw new Exception("Long content");
        Console.WriteLine("Unicode and formatted narrative passed, "+large.Length+" characters");
    }
}