# KnOwl UI route coverage register

EC-12 baseline: eeac21a3862cb025ff4ca4dc797adcb8941536e3, 2026-12-16.
Route-bearing Razor files: 57. Every route has an owning migration story.

This is a source coverage register, not a claim that every route has been browser-tested.
EC-53 closes coverage after story-level behavior checks. Optional sign-in presentation
is owned by EC-21; layouts/theme/navigation by EC-13/EC-17. Nonvisual download and
redirect routes retain their response contracts and are explicitly covered by EC-41.

| Source | Directive | Owner | Verification |
|---|---|---|---|
| src/KnOwl.ControlPlane.WebUI/Pages/Apis/Grpc.cshtml | @page "/apis/grpc" | EC-13 | Pending migration qualification |
| src/KnOwl.ControlPlane.WebUI/Pages/Apis/Index.cshtml | @page "/apis" | EC-13 | Pending migration qualification |
| src/KnOwl.ControlPlane.WebUI/Pages/Apis/Rest.cshtml | @page "/apis/rest" | EC-13 | Pending migration qualification |
| src/KnOwl.ControlPlane.WebUI/Pages/Contracts/ButterMorphDrafts.cshtml | @page | EC-13 | Pending migration qualification |
| src/KnOwl.ControlPlane.WebUI/Pages/Contracts/Commands/Edit.cshtml | @page "{id:guid}" | EC-25/EC-29/EC-37 | Pending migration qualification |
| src/KnOwl.ControlPlane.WebUI/Pages/Contracts/Commands/Index.cshtml | @page | EC-25/EC-29/EC-37 | Pending migration qualification |
| src/KnOwl.ControlPlane.WebUI/Pages/Contracts/Commands/New.cshtml | @page | EC-25/EC-29/EC-37 | Pending migration qualification |
| src/KnOwl.ControlPlane.WebUI/Pages/Contracts/Commands/NewVersion.cshtml | @page "{id:guid}" | EC-25/EC-29/EC-37 | Pending migration qualification |
| src/KnOwl.ControlPlane.WebUI/Pages/Contracts/Commands/Version.cshtml | @page "{id:guid}/versions/{versionId:guid}" | EC-25/EC-29/EC-37 | Pending migration qualification |
| src/KnOwl.ControlPlane.WebUI/Pages/Contracts/Commands/View.cshtml | @page | EC-25/EC-29/EC-37 | Pending migration qualification |
| src/KnOwl.ControlPlane.WebUI/Pages/Contracts/ContractArtifacts/Index.cshtml | @page | EC-33 | Pending migration qualification |
| src/KnOwl.ControlPlane.WebUI/Pages/Contracts/ContractReleases/Index.cshtml | @page | EC-33 | Pending migration qualification |
| src/KnOwl.ControlPlane.WebUI/Pages/Contracts/ContractReleases/View.cshtml | @page | EC-33 | Pending migration qualification |
| src/KnOwl.ControlPlane.WebUI/Pages/Contracts/Events/Edit.cshtml | @page "{id:guid}" | EC-25/EC-29/EC-37 | Pending migration qualification |
| src/KnOwl.ControlPlane.WebUI/Pages/Contracts/Events/Index.cshtml | @page | EC-25/EC-29/EC-37 | Pending migration qualification |
| src/KnOwl.ControlPlane.WebUI/Pages/Contracts/Events/New.cshtml | @page | EC-25/EC-29/EC-37 | Pending migration qualification |
| src/KnOwl.ControlPlane.WebUI/Pages/Contracts/Events/NewVersion.cshtml | @page "{id:guid}" | EC-25/EC-29/EC-37 | Pending migration qualification |
| src/KnOwl.ControlPlane.WebUI/Pages/Contracts/Events/Version.cshtml | @page "{id:guid}/versions/{versionId:guid}" | EC-25/EC-29/EC-37 | Pending migration qualification |
| src/KnOwl.ControlPlane.WebUI/Pages/Contracts/Events/View.cshtml | @page | EC-25/EC-29/EC-37 | Pending migration qualification |
| src/KnOwl.ControlPlane.WebUI/Pages/Contracts/MetadataFields/Edit.cshtml | @page "{id:guid}" | EC-25/EC-29/EC-37 | Pending migration qualification |
| src/KnOwl.ControlPlane.WebUI/Pages/Contracts/MetadataFields/Index.cshtml | @page | EC-25/EC-29/EC-37 | Pending migration qualification |
| src/KnOwl.ControlPlane.WebUI/Pages/Contracts/MetadataFields/New.cshtml | @page | EC-25/EC-29/EC-37 | Pending migration qualification |
| src/KnOwl.ControlPlane.WebUI/Pages/Contracts/MetadataFields/Version.cshtml | @page "{id:guid}/versions/{versionId:guid}" | EC-25/EC-29/EC-37 | Pending migration qualification |
| src/KnOwl.ControlPlane.WebUI/Pages/Contracts/MetadataFields/View.cshtml | @page "{id:guid}" | EC-25/EC-29/EC-37 | Pending migration qualification |
| src/KnOwl.ControlPlane.WebUI/Pages/Contracts/RuntimeEnvironments/Index.cshtml | @page | EC-33 | Pending migration qualification |
| src/KnOwl.ControlPlane.WebUI/Pages/Contracts/RuntimeNodes/Index.cshtml | @page | EC-33 | Pending migration qualification |
| src/KnOwl.ControlPlane.WebUI/Pages/Contracts/Schemas.cshtml | @page | EC-13 | Pending migration qualification |
| src/KnOwl.ControlPlane.WebUI/Pages/Contracts/TypeBundles/Index.cshtml | @page | EC-13 | Pending migration qualification |
| src/KnOwl.ControlPlane.WebUI/Pages/Contracts/TypeMappings/Index.cshtml | @page | EC-13 | Pending migration qualification |
| src/KnOwl.ControlPlane.WebUI/Pages/Contracts/Types/Edit.cshtml | @page "{id:guid}" | EC-25/EC-29/EC-37 | Pending migration qualification |
| src/KnOwl.ControlPlane.WebUI/Pages/Contracts/Types/Index.cshtml | @page | EC-25/EC-29/EC-37 | Pending migration qualification |
| src/KnOwl.ControlPlane.WebUI/Pages/Contracts/Types/New.cshtml | @page | EC-25/EC-29/EC-37 | Pending migration qualification |
| src/KnOwl.ControlPlane.WebUI/Pages/Contracts/Types/NewVersion.cshtml | @page "{id:guid}" | EC-25/EC-29/EC-37 | Pending migration qualification |
| src/KnOwl.ControlPlane.WebUI/Pages/Contracts/Types/Version.cshtml | @page "{id:guid}/versions/{versionId:guid}" | EC-25/EC-29/EC-37 | Pending migration qualification |
| src/KnOwl.ControlPlane.WebUI/Pages/Contracts/Types/View.cshtml | @page "{id:guid}" | EC-25/EC-29/EC-37 | Pending migration qualification |
| src/KnOwl.ControlPlane.WebUI/Pages/Error.cshtml | @page | EC-13 | Pending migration qualification |
| src/KnOwl.ControlPlane.WebUI/Pages/Index.cshtml | @page | EC-13 | Pending migration qualification |
| src/KnOwl.ControlPlane.WebUI/Pages/Nuget/Config.cshtml | @page "/nuget/config" | EC-13 | Pending migration qualification |
| src/KnOwl.ControlPlane.WebUI/Pages/Nuget/Packages.cshtml | @page "/nuget/packages" | EC-13 | Pending migration qualification |
| src/KnOwl.ControlPlane.WebUI/Pages/Privacy.cshtml | @page | EC-13 | Pending migration qualification |
| src/KnOwl.Documentation.WebUI/Pages/Documentation/Index.cshtml | @page "/documentation/spaces" | EC-41 | Pending migration qualification |
| src/KnOwl.Documentation.WebUI/Pages/Documentation/LegacyIndex.cshtml | @page "/documentation" | EC-41 | Pending migration qualification |
| src/KnOwl.Documentation.WebUI/Pages/Documentation/LegacyPage.cshtml | @page "/documentation/pages/{id:guid}" | EC-41 | Pending migration qualification |
| src/KnOwl.Documentation.WebUI/Pages/Documentation/LegacySpace.cshtml | @page "/documentation/{id:guid}" | EC-41 | Pending migration qualification |
| src/KnOwl.Documentation.WebUI/Pages/Documentation/LegacyTopic.cshtml | @page "/documentation/topics/{id:guid}" | EC-41 | Pending migration qualification |
| src/KnOwl.Documentation.WebUI/Pages/Documentation/LegacyView.cshtml | @page "/documentation/view/{spaceKey}/{topicKey}/{pageKey}/{version?}" | EC-41 | Pending migration qualification |
| src/KnOwl.Documentation.WebUI/Pages/Documentation/Package.cshtml | @page "/documentation/spaces/{spaceId:guid}/topics/{topicId:guid}/pages/{pageId:guid}/versions/{versionId:guid}/zip" | EC-41 | Pending migration qualification |
| src/KnOwl.Documentation.WebUI/Pages/Documentation/Page.cshtml | @page "/documentation/spaces/{spaceId:guid}/topics/{topicId:guid}/pages/{pageId:guid}/versions" | EC-41 | Pending migration qualification |
| src/KnOwl.Documentation.WebUI/Pages/Documentation/Source.cshtml | @page "/documentation/spaces/{spaceId:guid}/topics/{topicId:guid}/pages/{pageId:guid}/versions/{versionId:guid}/source" | EC-41 | Pending migration qualification |
| src/KnOwl.Documentation.WebUI/Pages/Documentation/Space.cshtml | @page "/documentation/spaces/{spaceId:guid}/topics" | EC-41 | Pending migration qualification |
| src/KnOwl.Documentation.WebUI/Pages/Documentation/Topic.cshtml | @page "/documentation/spaces/{spaceId:guid}/topics/{topicId:guid}/pages" | EC-41 | Pending migration qualification |
| src/KnOwl.Documentation.WebUI/Pages/Documentation/View.cshtml | @page "/documentation/spaces/{spaceId:guid}/topics/{topicId:guid}/pages/{pageId:guid}/versions/{versionId:guid}/view" | EC-41 | Pending migration qualification |
| src/KnOwl.Runtime.WebUI/Pages/Artifacts/Index.cshtml | @page | EC-45/EC-49 | Pending migration qualification |
| src/KnOwl.Runtime.WebUI/Pages/Artifacts/View.cshtml | @page "{id:guid}" | EC-45/EC-49 | Pending migration qualification |
| src/KnOwl.Runtime.WebUI/Pages/ControlPlanes/Index.cshtml | @page | EC-45/EC-49 | Pending migration qualification |
| src/KnOwl.Runtime.WebUI/Pages/Error.cshtml | @page | EC-45/EC-49 | Pending migration qualification |
| src/KnOwl.Runtime.WebUI/Pages/Index.cshtml | @page | EC-45/EC-49 | Pending migration qualification |
