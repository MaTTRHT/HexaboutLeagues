# AI-NOTES

## Hours per sitting
19/12/2026 (saturday) - 1 hour READ, QUESTIONS, SCOPE
20/12/2026            - 1~2 hours repository, unity CLI, unity MCP, finalized on AI model and plan to work with (ZCode)
21/12/2026            - 2 hours PRD, CAPACITY
22/12/2026            - 1.5 hours Updating PRD, CHOICES, Backend stub
23/12/2026            - 50 minutes Unity UI (without any connection to backend)
24/12/2026            - 40 minutes Connecting UI and backend stub and testing
25/12/2026            - 20 minutes finalizing ai/ folder, usage prompt-log, setup

## Model and effort per kind of work
Most of the planning was done with Sonnet-5.5 and GLM-5.4 Free Trial plan (and a prompting help from chatGPT)
all the folder structure, coding, testing, unity was done by GLM-5.4 and GLM-5.3-FLASH (inside ZCode with Free Trial plan)

## What I did to save usage
Designed a file structure to stop the AI from reading what it does not need for the task, gave AI detailed explanation about the task and what files should be read for them to save tokens, divided sessions into Planinng_Backend/UI/Integration so the context doesn't grow too much and stop halucinating and useless thinking and wasting tokens

## How the AI checked its Unity work without seeing the Editor
Installed com.unity.ai.assistant package and gave Built-in Unity MCP to my agent (ZCode)

## One AI mistake that would have hurt in production
- Inconsistency between the plan for backend and the changes it was assuming while thinking (had to double check and give strict prompt for it to not go wrong)
- Some UI work of it on Unity was buggy (I had to UI Design planned, it may worked better)

## What I would do differently
change my planning so it specifically puts more power for testing and getting the testing plan more indepth before starting to code the program, so each session doesn't plan a testing for itself if its sth that should have been done way before but the lack of it makes things redundant or maybe dangerous for project
