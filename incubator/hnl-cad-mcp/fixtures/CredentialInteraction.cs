using System;

namespace Hnl.CadMcp {
 // R81 isolated interaction prototype. NOT compiled into native Palette or installer.
 // No credential is retained by the coordinator; caller must clear the masked input
 // on context changes. All calls must run synchronously on the same UI thread.
 internal sealed class CredentialInteraction {
  internal enum Operation { Save, Load, Forget }
  internal sealed class Ticket {
   internal readonly string Provider;
   internal readonly Operation Action;
   internal Ticket(string provider,Operation action){Provider=provider;Action=action;}
  }
  readonly LocalCredentialVault vault;
  readonly int thread=System.Threading.Thread.CurrentThread.ManagedThreadId;
  string provider;
  Ticket pending;
  bool editable;
  internal CredentialInteraction(LocalCredentialVault fixtureVault){
   if(fixtureVault==null)throw new ArgumentNullException("fixtureVault");
   vault=fixtureVault;
  }
  void RequireThread(){
   if(System.Threading.Thread.CurrentThread.ManagedThreadId!=thread)throw new InvalidOperationException("Credential interaction must remain on its owning thread.");
  }
  // Call on every provider switch, busy/voice transition, edit, dialog close,
  // or other context invalidation, even when the provider name is unchanged.
  internal void ResetContext(string name,bool canEdit){
   RequireThread();pending=null;provider=name;editable=canEdit;
  }
  internal Ticket Begin(Operation action){
   RequireThread();pending=null;
   if(!editable||!LocalCredentialVault.Supports(provider)||!Enum.IsDefined(typeof(Operation),action))return null;
   pending=new Ticket(provider,action);return pending;
  }
  internal void Cancel(){RequireThread();pending=null;}
  // Consumes ticket before any operation, including a declined or invalid action.
  // The UI must display provider+operation and request explicit approval, then
  // revalidate its own context and masked input before calling. No automatic load.
  bool Consume(Ticket ticket,Operation action,bool approved){
   RequireThread();bool same=ticket!=null&&Object.ReferenceEquals(ticket,pending);
   pending=null;
   return same&&approved&&editable&&LocalCredentialVault.Supports(provider)&&
    String.Equals(ticket.Provider,provider,StringComparison.Ordinal)&&ticket.Action==action;
  }
  internal bool Save(Ticket ticket,bool approved,string key){
   if(!Consume(ticket,Operation.Save,approved))return false;
   vault.Save(provider,key);return true;
  }
  internal bool Load(Ticket ticket,bool approved,out string key){
   key=null;if(!Consume(ticket,Operation.Load,approved))return false;
   key=vault.Load(provider);return true;
  }
  internal bool Forget(Ticket ticket,bool approved){
   if(!Consume(ticket,Operation.Forget,approved))return false;
   vault.Forget(provider);return true;
  }
 }
}
