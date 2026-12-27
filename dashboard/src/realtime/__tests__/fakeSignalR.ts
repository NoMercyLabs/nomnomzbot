// -----------------------------------------------------------------------------
//  Copyright (c) NoMercy Labs.
//
//  This file is part of NomNomzBot. You may use, change and share it for free,
//  for any noncommercial purpose, under the PolyForm Noncommercial License
//  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
//  See LICENSE for details, and TRADEMARKS.md for the name and logo.
//
//  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
// -----------------------------------------------------------------------------

// A stand-in for @microsoft/signalr: records every call and lets a test push a server event.
export class FakeHubConnection {
  static instances: FakeHubConnection[] = [];
  // How many start() calls fail before one succeeds, across all connections.
  static startFailures = 0;
  static startCalls = 0;
  // The status the server refuses a token with at the handshake, or null when it takes it.
  static refusal: ((token: string) => number | null) | null = null;

  static at(index: number): FakeHubConnection {
    const found = FakeHubConnection.instances[index];

    if (!found)
      throw new Error(`no connection ${index} was opened`);

    return found;
  }

  readonly invocations: [string, ...unknown[]][] = [];
  readonly handlers: Map<string, ((payload: unknown) => void)[]> = new Map();
  private readonly closeCallbacks: (() => void)[] = [];

  // The same call a real connection makes when the transport drops or closes.
  readonly lifecycle = {
    close: () => this.closeCallbacks.forEach((callback) => callback()),
  };

  stopped = false;
  url = '';
  accessToken: () => string = () => '';

  constructor() {
    FakeHubConnection.instances.push(this);
  }

  on(event: string, handler: (payload: unknown) => void): void {
    this.handlers.set(event, [...(this.handlers.get(event) ?? []), handler]);
  }

  onclose(callback: () => void): void {
    this.closeCallbacks.push(callback);
  }

  start(): Promise<void> {
    FakeHubConnection.startCalls += 1;

    const refused = FakeHubConnection.refusal?.(this.accessToken()) ?? null;

    // The wording of the real client: HttpConnection wraps the HttpError of a refused negotiate.
    if (refused !== null)
      return Promise.reject(new Error(
        `Failed to complete negotiation with the server: Error: : Status code '${refused}'`,
      ));

    if (FakeHubConnection.startFailures > 0) {
      FakeHubConnection.startFailures -= 1;

      return Promise.reject(new Error('the server is not reachable'));
    }

    return Promise.resolve();
  }

  stop(): Promise<void> {
    this.stopped = true;
    this.lifecycle.close();

    return Promise.resolve();
  }

  // What the server answers to a call; a test replaces it to make a join fail.
  answer: (method: string, args: unknown[]) => { success: boolean; error?: string } = () => ({
    success: true,
  });

  // A dead socket: calls go out and nothing ever comes back.
  silent = false;

  invoke(method: string, ...args: unknown[]): Promise<{ success: boolean; error?: string }> {
    this.invocations.push([method, ...args]);

    if (this.silent)
      return new Promise(() => {});

    return Promise.resolve(this.answer(method, args));
  }

  receive(event: string, payload: unknown): void {
    for (const handler of this.handlers.get(event) ?? []) {
      handler(payload);
    }
  }
}

export class FakeHubConnectionBuilder {
  static logLevel: number | null = null;

  private url = '';
  private accessToken: () => string = () => '';

  configureLogging(level: number): this {
    FakeHubConnectionBuilder.logLevel = level;

    return this;
  }

  withUrl(url: string, options: { accessTokenFactory: () => string }): this {
    this.url = url;
    this.accessToken = options.accessTokenFactory;

    return this;
  }

  build(): FakeHubConnection {
    const connection = new FakeHubConnection();

    connection.url = this.url;
    connection.accessToken = this.accessToken;

    return connection;
  }
}

type SignalR = typeof import('@microsoft/signalr');

// The vi.mock factory every hub spec shares: the real module (enums such as LogLevel) with the fakes swapped in.
export async function fakeSignalR(importOriginal: () => Promise<SignalR>) {
  return {
    ...await importOriginal(),
    HubConnectionBuilder: FakeHubConnectionBuilder,
    HubConnection: FakeHubConnection,
  };
}
