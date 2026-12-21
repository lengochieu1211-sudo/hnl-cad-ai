export interface OpenTicket {
  readonly generation: number;
  readonly signal: AbortSignal;
}

/** Claim authority when the user initiates an open, not when slow I/O completes. */
export class OpenRequestGate {
  private generation = 0;
  private active: { ticket: OpenTicket; controller: AbortController } | null = null;

  get hasStarted() { return this.generation !== 0; }
  get busy() { return this.active !== null; }

  begin(): OpenTicket {
    this.cancel();
    const controller = new AbortController();
    const ticket = { generation: this.generation, signal: controller.signal };
    this.active = { ticket, controller };
    return ticket;
  }

  cancel() {
    this.active?.controller.abort();
    this.active = null;
    this.generation++;
  }

  isCurrent(ticket: OpenTicket): boolean {
    return this.active?.ticket === ticket && !ticket.signal.aborted;
  }

  finish(ticket: OpenTicket): boolean {
    if (!this.isCurrent(ticket)) return false;
    this.active = null;
    return true;
  }
}
