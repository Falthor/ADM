# Demo data

Fictitious data used for the README screenshots (CI job "README screenshots"):

- `adm-demo.json`: ADM export (Import › .json) with domains, sites, Application folders (Linux), a vSphere folder, classic RDP entries and variables. Anyone can import it to try ADM.
- `adm-config.json`: IT configuration with example platforms (`ADM_CONFIG`).
- `settings.json`: user settings of the screenshot run (English, dark theme).

`ADM.exe --screenshots <folder> --demo docs/demo/adm-demo.json` imports the file into the current profile, saves the pictures and closes ADM: run it only on a test profile or a CI runner.
