import { Component, Input } from "@angular/core";
@Component({
  selector: "ic",
  template:
    '<svg [attr.width]="size" [attr.height]="size" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.95" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><use [attr.href]="url"/></svg>',
})
export class Icon {
  @Input() name = "House";
  @Input() size = 22;
  get url() {
    return "/icons.svg#" + this.name;
  }
}
