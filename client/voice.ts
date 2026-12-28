import { Component, HostListener, inject, signal } from "@angular/core";
import { FormsModule } from "@angular/forms";
import { Icon } from "./shared";
import { request, Store } from "./store";
import type { Draft } from "./types";

interface Speech {
  lang: string;
  onresult: (event: { results: { transcript: string }[][] }) => void;
  onend: () => void;
  onerror: () => void;
  start(): void;
  abort(): void;
}
interface Browser {
  webkitSpeechRecognition?: new () => Speech;
  SpeechRecognition?: new () => Speech;
}

@Component({ selector: "hf-voice", imports: [FormsModule, Icon], templateUrl: "voice.html" })
export class Voice {
  s = inject(Store);
  t = this.s.t;
  text = signal("");
  recording = signal(false);
  wake = signal(false);
  busy = signal(false);
  draft = signal<Draft | null>(null);
  speech?: Speech;
  mic?: MediaRecorder;
  private session = 0;
  private timeout = 0;
  @HostListener("window:pagehide")
  @HostListener("document:visibilitychange")
  suspend() {
    this.mute();
    this.text.set("");
    this.draft.set(null);
    if (this.s.login || this.s.modal() === "voice") this.s.go("home");
  }
  close() {
    this.session++;
    if (this.mic && this.recording()) {
      this.mic.onstop = null;
      this.stop();
    }
    this.s.close();
    this.text.set("");
    this.draft.set(null);
    if (!this.wake()) this.mute();
  }
  stop() {
    clearTimeout(this.timeout);
    this.mic?.stream.getTracks().forEach((t) => {
      t.stop();
    });
    if (this.mic?.state === "recording") this.mic.stop();
    this.recording.set(false);
  }
  async listen() {
    if (!this.s.status().speech) {
      this.browser(false);
      return;
    }
    this.mute();
    const current = this.session;
    let stream: MediaStream | undefined;
    try {
      stream = await navigator.mediaDevices.getUserMedia({ audio: true });
      if (current !== this.session) {
        for (const track of stream.getTracks()) track.stop();
        return;
      }
      this.mic = new MediaRecorder(stream);
      const parts: Blob[] = [];
      this.mic.ondataavailable = (e) => parts.push(e.data);
      this.mic.onstop = async () => {
        this.busy.set(true);
        try {
          const result = await request<{ text: string }>("voice", new Blob(parts, { type: parts[0].type }));
          if (current === this.session) this.text.set(result.text);
        } catch (e) {
          this.s.report(e);
        } finally {
          this.busy.set(false);
        }
      };
      this.mic.start();
      this.timeout = window.setTimeout(() => this.mute(), 60000);
      this.recording.set(true);
    } catch {
      for (const track of stream?.getTracks() ?? []) track.stop();
      this.s.report("microphone");
    }
  }
  browser(handsFree: boolean) {
    this.mute();
    const w = window as Browser;
    const SpeechApi = w.SpeechRecognition ?? w.webkitSpeechRecognition;
    if (!SpeechApi) {
      this.s.report("microphone");
      return;
    }
    if (!confirm(this.t("O navegador pode enviar áudio ao provedor de voz. Continuar?"))) return;
    const speech = new SpeechApi();
    this.speech = speech;
    speech.lang = this.s.locale();
    this.wake.set(handsFree);
    this.recording.set(!handsFree);
    speech.onresult = (e) => {
      if (speech !== this.speech) return;
      const words = e.results[0][0].transcript.trim();
      const trigger = this.s.h.settings.wake;
      if (handsFree && !words.toLowerCase().startsWith(trigger.toLowerCase())) return;
      this.s.lock();
      this.s.go("home");
      this.s.modal.set("voice");
      this.text.set(handsFree ? words.slice(trigger.length).trim() : words);
      this.draft.set(null);
    };
    speech.onerror = () => this.mute();
    speech.onend = () => {
      this.recording.set(false);
      if (this.wake() && speech === this.speech)
        setTimeout(() => {
          if (this.wake() && speech === this.speech) speech.start();
        }, 500);
    };
    speech.start();
  }
  mute() {
    this.session++;
    if (this.mic && this.recording()) {
      this.mic.onstop = null;
      this.stop();
    }
    this.wake.set(false);
    this.recording.set(false);
    const s = this.speech;
    this.speech = undefined;
    if (s) {
      s.onerror = () => {};
      s.abort();
    }
  }
  async preview() {
    this.busy.set(true);
    try {
      this.draft.set(await request<Draft>("preview", { text: this.text() }));
    } catch (e) {
      this.s.report(e);
    } finally {
      this.busy.set(false);
    }
  }
  async confirmDraft() {
    try {
      this.busy.set(true);
      await this.s.send("capture", this.draft()?.proposal);
      this.close();
    } catch (e) {
      this.s.report(e);
    } finally {
      this.busy.set(false);
    }
  }
}
