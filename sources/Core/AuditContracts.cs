using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

public class NetworkScanDevice {
    public static readonly string[] Headers={"Nom","IP","État","Processeur","RAM totale","N° de série","MAC (IP cible)","Fabricant / modèle","Détail RAM","Stockage","Système","Domaine / groupe","BIOS","Interfaces réseau","Détails / limites"};
    public string Name="",IP="",CPU="",RAM="",Memory="",Disk="",Serial="",MAC="",Model="",OS="",Domain="",BIOS="",Adapters="",State="",Detail="";
    public string SystemRole="";
    public bool Detected,Hardware,AccessDenied;
    public string[] Cells(){return new[]{Name,IP,State,CPU,RAM,Serial,MAC,Model,Memory,Disk,OS,Domain,BIOS,Adapters,Detail};}
    public string Report(){return String.Join("\r\n",Cells().Select((value,i)=>Headers[i]+" : "+(String.IsNullOrWhiteSpace(value)?"Non disponible":value)));}
}
public sealed class AuditMachine {
    public string Key, Name, Site;
    public string Group="";
    public DateTime CapturedUtc;
    public NetworkScanDevice Hardware;
    public List<string[]> Software=new List<string[]>(), Services=new List<string[]>(), Updates=new List<string[]>();
    public List<string> Issues=new List<string>();
}

public sealed class AuditSession {
    public string Id, Name;
    public DateTime CreatedUtc;
    public DateTime? ClosedUtc;
    public List<AuditMachine> Machines=new List<AuditMachine>();
    public List<AuditNetworkScan> NetworkScans=new List<AuditNetworkScan>();
    public override string ToString(){return Name+" — "+CreatedUtc.ToLocalTime().ToString("dd/MM/yyyy HH:mm")+(ClosedUtc.HasValue?" — Terminé":" — En cours");}
}

public sealed class AuditNetworkScan {
    public string Id, Range, Scanner;
    public DateTime StartedUtc, CompletedUtc;
    public int AddressCount;
    public bool Wmi, Snmp;
    public List<NetworkScanDevice> Rows=new List<NetworkScanDevice>();
}
