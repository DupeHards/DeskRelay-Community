using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;

public static class MaintenanceUpdates {
    sealed class ComScope : IDisposable {
        readonly List<object> items=new List<object>();
        public dynamic Create(string id){return Own(Activator.CreateInstance(Type.GetTypeFromProgID(id,true)));}
        public dynamic Own(object item){if(item!=null&&Marshal.IsComObject(item))items.Add(item);return item;}
        public void Dispose(){for(int i=items.Count-1;i>=0;i--)try{Marshal.ReleaseComObject(items[i]);}catch(InvalidComObjectException){}}
    }
    static string Result(int code){switch(code){case 0:return "Non démarré";case 1:return "En cours";case 2:return "Réussi";case 3:return "Terminé avec erreurs";case 4:return "Échec";case 5:return "Annulé";default:return "Code "+code;}}
    static string KB(string title){return String.Join(", ",Regex.Matches(title??"",@"\bKB\d{4,10}\b",RegexOptions.IgnoreCase).Cast<Match>().Select(m=>m.Value.ToUpperInvariant()).Distinct());}
    static dynamic Searcher(ComScope com,dynamic session){dynamic search=com.Own(session.CreateUpdateSearcher());search.Online=false;return search;}
    public static List<MaintenanceRow> Installed(){
        var rows=new List<MaintenanceRow>();using(var com=new ComScope()){
            dynamic session=com.Create("Microsoft.Update.Session"), search=Searcher(com,session), result=com.Own(search.Search("IsInstalled=1 and Type='Software'"));
            if((int)result.ResultCode!=2&&(int)result.ResultCode!=3)throw new InvalidOperationException("Le catalogue Windows Update n'a pas répondu : "+Result((int)result.ResultCode));
            dynamic updates=com.Own(result.Updates);
            for(int i=0;i<(int)updates.Count;i++)using(var entry=new ComScope()){
                dynamic update=entry.Own(updates.Item(i)), id=entry.Own(update.Identity), ids=entry.Own(update.KBArticleIDs);
                var numbers=new List<string>();for(int j=0;j<(int)ids.Count;j++)numbers.Add("KB"+(string)ids.Item(j));
                string name=(string)update.Title,kb=numbers.Count==0?KB(name):String.Join(", ",numbers);bool allowed=(bool)update.IsUninstallable;
                rows.Add(new MaintenanceRow{Key=(string)id.UpdateID,Revision=(int)id.RevisionNumber,Name=name,Allowed=allowed,State=kb,Detail=allowed?"Désinstallation signalée compatible":"Non désinstallable via Windows Update"});
            }
        }return rows.OrderBy(row=>row.Name,StringComparer.CurrentCultureIgnoreCase).ToList();
    }
    public static List<MaintenanceRow> History(){
        var rows=new List<MaintenanceRow>();using(var com=new ComScope()){
            dynamic session=com.Create("Microsoft.Update.Session"), search=Searcher(com,session);
            int count=(int)search.GetTotalHistoryCount();
            for(int offset=0;offset<count;offset+=150)using(var batch=new ComScope()){
                dynamic history=batch.Own(search.QueryHistory(offset,Math.Min(150,count-offset)));
                for(int i=0;i<(int)history.Count;i++)using(var item=new ComScope()){
                    dynamic entry=item.Own(history.Item(i));string name=(string)entry.Title;int op=(int)entry.Operation, code=(int)entry.ResultCode;
                    rows.Add(new MaintenanceRow{Key=KB(name),Name=name,State=((DateTime)entry.Date).ToLocalTime().ToString("dd/MM/yyyy HH:mm",CultureInfo.CurrentCulture),Detail=(op==1?"Installation":op==2?"Désinstallation":"Opération "+op)+" • "+Result(code)+(code==2?"":" • 0x"+unchecked((uint)(int)entry.HResult).ToString("X8"))});
                }
            }
        }return rows;
    }
    public static void Uninstall(MaintenanceRow selected,Action<string> output){
        WindowsMaintenance.RequireAdmin();
        Guid id;if(!Guid.TryParse(selected.Key,out id)||selected.Revision<0||!selected.Allowed)throw new ArgumentException("Mise à jour non désinstallable.");
        using(var com=new ComScope()){
            dynamic session=com.Create("Microsoft.Update.Session"), search=Searcher(com,session);
            dynamic found=com.Own(search.Search("IsInstalled=1 and UpdateID='"+id.ToString("D")+"' and RevisionNumber="+selected.Revision.ToString(CultureInfo.InvariantCulture))), updates=com.Own(found.Updates);
            if((int)updates.Count!=1)throw new InvalidOperationException("La mise à jour n'est plus identifiable comme installée. Actualisez la liste.");
            dynamic update=com.Own(updates.Item(0));
            if(!(bool)update.IsUninstallable)throw new InvalidOperationException("Windows indique que cette mise à jour ne peut pas être désinstallée.");
            dynamic installer=com.Own(session.CreateUpdateInstaller());
            if((bool)installer.IsBusy)throw new InvalidOperationException("Windows Update effectue déjà une opération.");
            dynamic list=com.Create("Microsoft.Update.UpdateColl");list.Add(update);installer.Updates=list;
            output("Désinstallation Windows Update : "+(string)update.Title);
            dynamic result=com.Own(installer.Uninstall()), item=com.Own(result.GetUpdateResult(0));
            int overall=(int)result.ResultCode, code=(int)item.ResultCode, hr=(int)item.HResult;
            output("Résultat Windows Update : "+Result(overall)+" ; mise à jour : "+Result(code)+" (0x"+unchecked((uint)hr).ToString("X8")+").");
            if((bool)result.RebootRequired||(bool)item.RebootRequired)output("Redémarrage nécessaire. Planifiez-le après avoir sauvegardé le travail en cours.");
            if(overall!=2||code!=2||hr<0)throw new InvalidOperationException("La désinstallation n'est pas confirmée comme réussie.");
        }
    }
}
