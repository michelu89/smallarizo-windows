# Smallarizo

A small offline tray app that makes copies of images and PDFs smaller. The person drops files, picks a **Goal**, and takes the **Results** wherever they need them.

## Arriving files

**Handle**:
The thin strip at the edge of the screen that catches dragged files and opens the **Drop zone**.
_Avoid_: Edge handle, grip, Griff

**Drop zone**:
The area that slides out of the **Handle** while files are dragged onto it.
_Avoid_: Drop area, Ablagezone

**Original**:
A file the person handed to Smallarizo. It is never changed, moved or deleted.
_Avoid_: Source file, input

## Shrinking

**Goal**:
What the person wants a **Batch** to achieve: looking like the **Original**, fitting under a **Target size**, or being as small as possible.
_Avoid_: Mode, preset

**Target size**:
The largest size in bytes a **Result** may have under a size **Goal**.
_Avoid_: Budget, limit

**Batch**:
The set of **Originals** started together with one **Goal**.
_Avoid_: Run, group

**Job**:
The work of shrinking one **Original** within a **Batch**.
_Avoid_: Task, item

**Session**:
Everything since the panel opened: one or more **Batches**, their **Results**, and passwords given along the way. It ends when the person closes the panel.
_Avoid_: Run

## Results

**Result**:
The smaller copy of one **Original**, kept temporarily until it is saved or dragged out.
_Avoid_: Output, compressed file

**Quality level**:
How visible the difference between a **Result** and its **Original** is: lossless, no visible difference, slightly visible or clearly visible.
_Avoid_: Quality label, score

**Better-quality alternative**:
A second, larger **Result** with a better **Quality level** that the person can swap in.
_Avoid_: Alternative, swap result

**Pass-through**:
A **Result** that is the unchanged **Original**, because shrinking would not help or is not allowed (for example a signed PDF).
_Avoid_: Skipped, copy

**Merged PDF**:
One new PDF built from several **Results** in an order the person chooses, then shrunk as a new **Batch**.
_Avoid_: Combined file

**Save mode**:
Where **Results** go automatically: nowhere (temporary only), next to the **Original**, or into a chosen folder.
_Avoid_: Output location
