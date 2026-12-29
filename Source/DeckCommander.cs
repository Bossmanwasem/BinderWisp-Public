using System;
using System.Collections.Generic;
using System.Linq;

public partial class Catalog {
    public sealed class CommanderChoice {public string CardId,PrintingId;}
    public Dictionary<string,CommanderChoice> DeckCommanders=new Dictionary<string,CommanderChoice>(StringComparer.OrdinalIgnoreCase);
    internal Card AssignedCommander(string deck,IEnumerable<Card> entries){
        CommanderChoice choice;
        if(deck==null||!DeckCommanders.TryGetValue(deck,out choice)||choice==null)return null;
        var cards=entries.Where(c=>!c.Removed&&string.Equals(c.Location,deck,StringComparison.OrdinalIgnoreCase)).ToList();
        return cards.FirstOrDefault(c=>c.Id==choice.CardId||c.ExtraScans.Any(s=>s.Id==choice.CardId))??
            cards.FirstOrDefault(c=>c.Verified&&c.Reference.id==choice.PrintingId);
    }
    internal void SetDeckCommander(string deck,Card card){
        if(!Storage.IsDeck(deck)||(card!=null&&(!Live.Contains(card)||!string.Equals(card.Location,deck,StringComparison.OrdinalIgnoreCase))))
            throw new InvalidOperationException("Choose a card currently in this deck.");
        var previous=DeckCommanders;
        DeckCommanders=new Dictionary<string,CommanderChoice>(previous,StringComparer.OrdinalIgnoreCase);
        if(card==null)DeckCommanders.Remove(deck);
        else DeckCommanders[deck]=new CommanderChoice{CardId=card.Id,PrintingId=card.Verified?card.Reference.id:null};
        try{Save();}catch{DeckCommanders=previous;throw;}
    }
}
