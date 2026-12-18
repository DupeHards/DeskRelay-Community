using System;
using System.IO;
using System.Linq;

public sealed class MigrationPlan {
    public int Profiles, Folders, Files, Warnings, Printers, Applications;
    public long Bytes, RequiredBytes;

    public static MigrationPlan Describe(UserMigrationManifest selection){
        var files=selection.Files.Where(f=>!f.Directory);
        var inventory=selection.Inventory;
        var result=new MigrationPlan {
            Profiles=selection.Profiles.Count, Folders=selection.Folders.Count,
            Files=files.Count(), Bytes=files.Sum(f=>f.Length),
            Warnings=selection.Issues.Count,
            Printers=inventory==null?0:inventory.Printers.Count,
            Applications=inventory==null?0:inventory.Applications.Count
        };
        if(result.Files==0) throw new IOException("Aucun fichier transférable dans la sélection.");
        result.RequiredBytes=checked(2*result.Bytes+16777216L);
        return result;
    }

    public string Summary(){
        return String.Format("{0} profil(s) • {1} dossier(s) • {2} fichier(s)\r\n"+
            "Volume : {3:N0} octets\r\nEspace conseillé pour la préparation : {4:N0} Mio\r\n"+
            "Inventaire : {5} application(s), {6} imprimante(s)\r\n"+
            "Anomalies à vérifier : {7}",Profiles,Folders,Files,Bytes,
            Math.Ceiling(RequiredBytes/1048576d),Applications,Printers,Warnings);
    }
}
