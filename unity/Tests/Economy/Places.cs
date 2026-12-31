using Zhulu.Simulation;
using static Zhulu.Simulation.RealmState;
using System.Text.Json;
partial class Program{
    static void Places(){
        var r=New(2718,false);
        var home=r.Cells[r.Local.Capital];
        Console.Error.WriteLine($"Home {home.Id} {home.Name} {home.X} {home.Y}");
        var ids=new HashSet<int>(){home.Id};
        for(int k=0;k<6;k++)foreach(int i in ids.ToArray())
            foreach(int j in r.Cells[i].Links)if(r.Cells[j].Site!=WorldSite.Clearing)ids.Add(j);
        var region=ids.Select(i=>r.Cells[i]).OrderBy(c=>c.Id).Select(c=>new{id=c.Id,name=c.Name,site=(int)c.Site,x=c.X,y=c.Y,links=c.Links,g=c.Garrison});
        Console.WriteLine(JsonSerializer.Serialize(region, new JsonSerializerOptions{Encoder=System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping}));
    }
}
