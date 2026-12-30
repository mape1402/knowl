using System.Reflection;
using System.Text.Json;
using ButterMorph.Language;
using ButterMorph.Language.CSharp;
using ButterMorph.Web.Razor;
using KnOwl.Contracts.Artifacts;
using KnOwl.ControlPlane.Application;
using KnOwl.ControlPlane.WebUI.ButterMorph;
using KnOwl.ControlPlane.WebUI.ContractMetadata;
using KnOwl.ControlPlane.Design.Core;
using KnOwl.ControlPlane.Distribution.Storage;
using ButterMorph.SchemaDesign;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using KnOwlSchemaTypeDefinition = KnOwl.ControlPlane.Design.Core.SchemaTypeDefinition;
using ButterMorphSchemaTypeDefinition = ButterMorph.SchemaDesign.SchemaTypeDefinition;

namespace KnOwl.Tests;

public sealed class ButterMorphAdapterTests
{
    [Theory]
    [InlineData("command-create-request:new:")]
    [InlineData("command-create-reply:new:")]
    [InlineData("command-version-request:new:")]
    [InlineData("command-version-reply:new:")]
    public async Task Reopening_a_captured_payload_preserves_its_definition(string prefix)
    {
        var context = prefix + Guid.NewGuid();
        var store = new KnOwlButterMorphDraftStore();
        store.SavePayloadSchema(context, """{"key":"saved-command","name":"Saved command","version":"2.1.0","versionComment":"Retained comment","type":"object","properties":{}}""");
        var page = new KnOwl.ControlPlane.WebUI.Pages.Contracts.ButterMorphDraftsModel(store);
        page.OnGetPayloadSchema(context);
        var host = CreatePayloadSchemaHost(store: store);

        var result = await host.Load(new ButterMorphPayloadSchemaDesignerLoadRequest { ContextKey = context });

        Assert.Equal("saved-command", result.Definition.Key);
        Assert.Equal("Saved command", result.Definition.Name);
        Assert.Equal("Draft", result.Definition.Version);
        Assert.Equal("Retained comment", result.Definition.VersionComment);
    }

    [Fact]
    public void ContextKeysRoundTripGuidIdentifiers()
    {
        var id = Guid.NewGuid();
        var eventVersionKey = KnOwlButterMorphContext.EventVersion(id);
        var eventEditKey = KnOwlButterMorphContext.EditEventVersion(id);
        var commandVersionKey = KnOwlButterMorphContext.CommandVersion(id);
        var commandRequestEditKey = KnOwlButterMorphContext.EditCommandVersionRequest(id);
        var commandReplyEditKey = KnOwlButterMorphContext.EditCommandVersionReply(id);

        Assert.True(KnOwlButterMorphContext.TryReadGuid(eventVersionKey, "event-version:new:", out var eventId));
        Assert.True(KnOwlButterMorphContext.TryReadGuid(eventEditKey, "event-version:edit:", out var eventEditId));
        Assert.True(KnOwlButterMorphContext.TryReadGuid(commandVersionKey, "command-version:new:", out var commandId));
        Assert.True(KnOwlButterMorphContext.TryReadGuid(commandRequestEditKey, "command-version-request:edit:", out var commandRequestEditId));
        Assert.True(KnOwlButterMorphContext.TryReadGuid(commandReplyEditKey, "command-version-reply:edit:", out var commandReplyEditId));
        Assert.Equal(id, eventId);
        Assert.Equal(id, eventEditId);
        Assert.Equal(id, commandId);
        Assert.Equal(id, commandRequestEditId);
        Assert.Equal(id, commandReplyEditId);
        Assert.False(KnOwlButterMorphContext.TryReadGuid(eventVersionKey, "command-version:new:", out _));
    }

    [Fact]
    public void ContextKeysExposeReadOnlyViewerTargets()
    {
        var id = Guid.NewGuid();

        Assert.True(KnOwlButterMorphContext.TryReadGuid(KnOwlButterMorphContext.ViewEventVersion(id), "event-version:view:", out var eventVersionId));
        Assert.True(KnOwlButterMorphContext.TryReadGuid(KnOwlButterMorphContext.ViewCommandVersionRequest(id), "command-version-request:view:", out var requestVersionId));
        Assert.True(KnOwlButterMorphContext.TryReadGuid(KnOwlButterMorphContext.ViewCommandVersionReply(id), "command-version-reply:view:", out var replyVersionId));

        Assert.Equal(id, eventVersionId);
        Assert.Equal(id, requestVersionId);
        Assert.Equal(id, replyVersionId);
        Assert.Equal($"artifact:view:reply:{id}", KnOwlButterMorphContext.ViewArtifact(id, "reply"));
    }

    [Fact]
    public void DraftStoreReturnsEmptyValuesForUnknownContext()
    {
        KnOwlButterMorphDraftStore store = new();

        Assert.Equal(string.Empty, store.TakePayloadSchema("missing"));
        Assert.Null(store.TakeCreatedEvent("missing"));
        Assert.Null(store.TakeCreatedCommand("missing"));
    }

    [Fact]
    public void DraftStoreReturnsSavedValuesByContext()
    {
        KnOwlButterMorphDraftStore store = new();
        var eventId = Guid.NewGuid();
        var commandId = Guid.NewGuid();

        store.SavePayloadSchema("ctx", "{\"type\":\"object\"}");
        store.SaveCreatedEvent("ctx", eventId);
        store.SaveCreatedCommand("ctx", commandId);

        Assert.Equal("{\"type\":\"object\"}", store.GetPayloadSchema("ctx"));
        Assert.Equal(eventId, store.GetCreatedEvent("ctx"));
        Assert.Equal(commandId, store.GetCreatedCommand("ctx"));
        Assert.Equal("{\"type\":\"object\"}", store.TakePayloadSchema("ctx"));
        Assert.Equal(eventId, store.TakeCreatedEvent("ctx"));
        Assert.Equal(commandId, store.TakeCreatedCommand("ctx"));

        Assert.Equal(string.Empty, store.TakePayloadSchema("ctx"));
        Assert.Null(store.TakeCreatedEvent("ctx"));
        Assert.Null(store.TakeCreatedCommand("ctx"));
    }

    [Fact]
    public void DraftStoreExpiresUnconsumedEntries()
    {
        var clock = new MutableTimeProvider(DateTimeOffset.Parse("2026-11-03T18:00:00Z"));
        var store = new KnOwlButterMorphDraftStore(clock, new KnOwlButterMorphDraftStoreOptions
        {
            Retention = TimeSpan.FromMinutes(5)
        });

        store.SavePayloadSchema("expired", "{\"type\":\"object\"}");
        clock.Advance(TimeSpan.FromMinutes(5));

        Assert.Equal(1, store.PurgeExpired());
        Assert.Equal(string.Empty, store.TakePayloadSchema("expired"));
    }

    [Fact]
    public void DraftStoreEvictsTheOldestEntryAtCapacity()
    {
        var clock = new MutableTimeProvider(DateTimeOffset.Parse("2026-11-03T18:00:00Z"));
        var store = new KnOwlButterMorphDraftStore(clock, new KnOwlButterMorphDraftStoreOptions
        {
            Retention = TimeSpan.FromHours(1),
            MaximumEntries = 2
        });

        store.SavePayloadSchema("first", "first");
        clock.Advance(TimeSpan.FromSeconds(1));
        store.SavePayloadSchema("second", "second");
        clock.Advance(TimeSpan.FromSeconds(1));
        store.SavePayloadSchema("third", "third");

        Assert.Equal(string.Empty, store.TakePayloadSchema("first"));
        Assert.Equal("second", store.TakePayloadSchema("second"));
        Assert.Equal("third", store.TakePayloadSchema("third"));
    }

    [Fact]
    public void MapperNormalizesKeysForCatalogIdentifiers()
    {
        Assert.Equal("customer-registered", KnOwlButterMorphDefinitionMapper.NormalizeKey(" Customer Registered! "));
        Assert.Equal("schema", KnOwlButterMorphDefinitionMapper.NormalizeKey("---"));
    }

    [Fact]
    public void MapperConvertsSchemaTypeVersionToCatalogItem()
    {
        ButterMorphSchemaTypeDefinition definition = new()
        {
            Key = "EmailAddress",
            Name = "Email Address",
            Description = "Customer email",
            Version = "1.2.0",
            BaseType = "string",
            Schema = KnOwlButterMorphDefinitionMapper.ParseElement("{\"type\":\"string\",\"pattern\":\"@\"}"),
            JsonSchema = "{\"type\":\"string\",\"pattern\":\"@\"}"
        };

        KnOwlSchemaTypeDefinition entity = new()
        {
            Key = "EmailAddress",
            Name = "Email Address",
            IsSystem = false
        };
        SchemaTypeVersion version = new()
        {
            VersionNumber = "1.2.0",
            DefinitionJson = KnOwlButterMorphDefinitionMapper.SerializeSchemaTypeDefinition(definition)
        };

        var item = KnOwlButterMorphDefinitionMapper.ToCatalogItem(entity, version, isSystem: false);

        Assert.Equal("EmailAddress", item.TypeId);
        Assert.Equal("EmailAddress@1.2.0", item.TypeVersionId);
        Assert.Equal("string", item.BaseType);
        Assert.Contains("pattern", item.JsonSchema, StringComparison.Ordinal);
        Assert.False(item.IsSystem);
    }

    [Fact]
    public void MapperConvertsMetadataScopesBetweenKnOwlAndButterMorph()
    {
        var knowlScopes = KnOwlButterMorphDefinitionMapper.ToKnOwlScopes(["Field"]);
        var butterMorphScopes = KnOwlButterMorphDefinitionMapper.ToButterMorphScopes("[\"events\"]");
        var schemaOnlyScopes = KnOwlButterMorphDefinitionMapper.ToButterMorphScopes("[\"Schema\"]");

        Assert.Contains("events", knowlScopes);
        Assert.Contains("commands", knowlScopes);
        Assert.Contains("Schema", butterMorphScopes);
        Assert.DoesNotContain("Field", butterMorphScopes);
        Assert.Equal(["Schema"], schemaOnlyScopes);
    }

    [Fact]
    public void MapperNormalizesRequiredMetadataCatalogIdentityFromPersistedEntity()
    {
        ContractFieldMetadataDefinition entity = new()
        {
            Id = Guid.NewGuid(),
            Key = "sample-pii-classification",
            Name = "Sample PII Classification",
            Description = "Governance classification",
            IsActive = true
        };
        ContractFieldMetadataVersion version = new()
        {
            VersionNumber = "1.1.0",
            Comment = "Adds confidential.",
            IsActive = true,
            DefinitionJson = """
                {
                  "key": "stale-key",
                  "name": "PII",
                  "version": "0.1.0",
                  "versionComment": "",
                  "dataType": "string",
                  "appliesTo": ["Schema", "Field"],
                  "isRequired": true,
                  "isActive": true,
                  "validation": { "enum": ["none", "internal", "confidential"] }
                }
                """
        };

        var item = KnOwlButterMorphDefinitionMapper.ToCatalogItem(entity, version);

        Assert.Equal("sample-pii-classification", item.Key);
        Assert.Equal("1.1.0", item.Version);
        Assert.True(item.IsRequired);
        Assert.Equal("[\"Schema\"]", item.AppliesToJson);
        Assert.DoesNotContain("Field", item.AppliesToJson, StringComparison.Ordinal);
        Assert.Contains("confidential", item.Validation, StringComparison.Ordinal);
    }

    [Fact]
    public void MapperPreservesOptionalDualScopeMetadata()
    {
        ContractFieldMetadataDefinition entity = new()
        {
            Id = Guid.NewGuid(),
            Key = "classification",
            Name = "Classification",
            IsActive = true
        };
        ContractFieldMetadataVersion version = new()
        {
            VersionNumber = "1.0.0",
            IsActive = true,
            DefinitionJson = """
                {
                  "dataType": "string",
                  "appliesTo": ["Schema", "Field"],
                  "isRequired": false,
                  "isActive": true
                }
                """
        };

        var item = KnOwlButterMorphDefinitionMapper.ToCatalogItem(entity, version);

        Assert.Equal("[\"Schema\",\"Field\"]", item.AppliesToJson);
    }

    [Fact]
    public void MapperKeepsSchemaOnlyMetadataOutOfFieldRequiredValidation()
    {
        ContractFieldMetadataDefinition entity = new()
        {
            Id = Guid.NewGuid(),
            Key = "source-system",
            Name = "Source System",
            IsActive = true
        };
        ContractFieldMetadataVersion version = new()
        {
            VersionNumber = "1.0.0",
            IsActive = true,
            DefinitionJson = """
                {
                  "dataType": "string",
                  "appliesTo": ["Schema"],
                  "isRequired": true,
                  "isActive": true
                }
                """
        };

        var item = KnOwlButterMorphDefinitionMapper.ToCatalogItem(entity, version);

        Assert.Equal("[\"Schema\"]", item.AppliesToJson);
        Assert.DoesNotContain("Field", item.AppliesToJson, StringComparison.Ordinal);
    }

    [Fact]
    public void MapperPreservesExplicitFieldMetadataScope()
    {
        ContractFieldMetadataDefinition entity = new()
        {
            Id = Guid.NewGuid(),
            Key = "security-classification",
            Name = "Security Classification",
            IsActive = true
        };
        ContractFieldMetadataVersion version = new()
        {
            VersionNumber = "1.0.0",
            IsActive = true,
            DefinitionJson = """
                {
                  "dataType": "string",
                  "appliesTo": ["Field"],
                  "isRequired": false,
                  "isActive": true
                }
                """
        };

        var item = KnOwlButterMorphDefinitionMapper.ToCatalogItem(entity, version);

        Assert.Equal("[\"Field\"]", item.AppliesToJson);
    }

    [Fact]
    public async Task LegacyMetadataCatalogIncludesExplicitFieldScopedCustomFields()
    {
        ContractFieldMetadataDefinition entity = new()
        {
            Id = Guid.NewGuid(),
            Key = "sample-pii-classification",
            Name = "Sample PII Classification",
            IsActive = true,
            Versions =
            [
                new ContractFieldMetadataVersion
                {
                    VersionNumber = "1.0.0",
                    IsActive = true,
                    DefinitionJson = """
                        {
                          "dataType": "string",
                          "appliesTo": ["Field"],
                          "isRequired": true,
                          "isActive": true
                        }
                        """
                }
            ]
        };

        var json = await ContractFieldMetadataCatalog.GetApplicableMetadataJsonAsync(new MetadataInteractionStub([entity]), "events", authorizer: new KnOwl.Contracts.Authorization.KnOwlDevelopmentAuthorizer("Testing"));

        Assert.Contains("sample-pii-classification", json, StringComparison.Ordinal);
        Assert.Contains("\"isRequired\":true", json, StringComparison.Ordinal);
    }

    [Fact]
    public async Task LegacyMetadataCatalogDoesNotTreatSchemaOnlyMetadataAsFieldMetadata()
    {
        ContractFieldMetadataDefinition entity = new()
        {
            Id = Guid.NewGuid(),
            Key = "source-system",
            Name = "Source System",
            IsActive = true,
            Versions =
            [
                new ContractFieldMetadataVersion
                {
                    VersionNumber = "1.0.0",
                    IsActive = true,
                    DefinitionJson = """
                        {
                          "dataType": "string",
                          "appliesTo": ["Schema"],
                          "isRequired": true,
                          "isActive": true
                        }
                        """
                }
            ]
        };

        var json = await ContractFieldMetadataCatalog.GetApplicableMetadataJsonAsync(new MetadataInteractionStub([entity]), "events", authorizer: new KnOwl.Contracts.Authorization.KnOwlDevelopmentAuthorizer("Testing"));

        Assert.DoesNotContain("source-system", json, StringComparison.Ordinal);
    }

    [Fact]
    public void MetadataCatalogCoversInvalidAppliesToAndScopeFallbacks()
    {
        var method = typeof(ContractFieldMetadataCatalog).GetMethod("AppliesToContractSection", BindingFlags.NonPublic | BindingFlags.Static)
            ?? throw new InvalidOperationException("AppliesToContractSection was not found.");

        Assert.Empty(ContractFieldMetadataCatalog.ParseAppliesTo("{"));
        Assert.True((bool)method.Invoke(null, [Array.Empty<string>(), "events"])!);
        Assert.True((bool)method.Invoke(null, [new[] { "events" }, "events"])!);
        Assert.True((bool)method.Invoke(null, [new[] { "Field" }, "events"])!);
        Assert.False((bool)method.Invoke(null, [new[] { "Schema" }, "events"])!);
    }

    [Fact]
    public void MapperNormalizesNestedJsonStringsInCustomFieldDefinition()
    {
        CustomFieldDefinition definition = new()
        {
            Key = "retentionDays",
            Name = "Retention Days",
            Description = "Retention policy",
            Version = "1.0.0",
            DataType = "integer",
            IsActive = true,
            Validation = new Dictionary<string, JsonElement>
            {
                ["minimum"] = KnOwlButterMorphDefinitionMapper.ParseElement("1")
            }
        };

        var json = KnOwlButterMorphDefinitionMapper.SerializeCustomFieldDefinition(definition);

        Assert.Contains("\"validation\":{", json, StringComparison.Ordinal);
        Assert.DoesNotContain("\\\"minimum\\\"", json, StringComparison.Ordinal);
    }

    [Fact]
    public void MapperNormalizesWhitespaceScopesAndNestedPersistedJsonStrings()
    {
        ContractFieldMetadataDefinition entity = new()
        {
            Id = Guid.NewGuid(),
            Key = "retention-days",
            Name = "Retention Days",
            IsActive = true
        };
        ContractFieldMetadataVersion version = new()
        {
            VersionNumber = "2.0.0",
            IsActive = true,
            DefinitionJson = """
                {
                  "dataType": "integer",
                  "appliesTo": [" ", "Unknown"],
                  "isRequired": false,
                  "isActive": true,
                  "validation": "{\"minimum\":1}",
                  "childrenDefinition": "{\"type\":\"object\"}",
                  "arrayItemDefinition": "[{\"type\":\"string\"}]"
                }
                """
        };

        var item = KnOwlButterMorphDefinitionMapper.ToCatalogItem(entity, version);

        Assert.Equal("[\"Schema\"]", item.AppliesToJson);
        Assert.Contains("\"minimum\":1", item.Validation, StringComparison.Ordinal);
        Assert.Contains("\"type\":\"object\"", item.ChildrenDefinitionJson, StringComparison.Ordinal);
        Assert.Contains("\"type\":\"string\"", item.ArrayItemDefinitionJson, StringComparison.Ordinal);
    }

    [Fact]
    public async Task PayloadSchemaHostLoadsActiveMetadataCatalogItems()
    {
        var metadata = new ContractFieldMetadataDefinition
        {
            Id = Guid.NewGuid(),
            Key = "contract-category",
            Name = "Contract Category",
            IsActive = true,
            Versions =
            [
                new ContractFieldMetadataVersion
                {
                    Id = Guid.NewGuid(),
                    VersionNumber = "1.0.0",
                    IsActive = true,
                    DefinitionJson = KnOwlButterMorphDefinitionMapper.SerializeCustomFieldDefinition(new CustomFieldDefinition
                    {
                        Key = "contract-category",
                        Name = "Contract Category",
                        Version = "1.0.0",
                        DataType = "string",
                        AppliesTo = ["Schema"],
                        IsRequired = true
                    })
                }
            ]
        };
        var host = new KnOwlPayloadSchemaDesignerHost(
            new EventInteractionStub(),
            new CommandInteractionStub(),
            new SchemaTypeInteractionStub(),
            new MetadataInteractionStub([metadata]),
            new KnOwlButterMorphDraftStore(), authorizer: new KnOwl.Contracts.Authorization.KnOwlDevelopmentAuthorizer("Testing"));

        var result = await host.Load(new global::ButterMorph.Web.Razor.ButterMorphPayloadSchemaDesignerLoadRequest
        {
            ContextKey = KnOwlButterMorphContext.CommandNew()
        });

        Assert.Contains(result.MetadataFields, x => x.Key == "contract-category");
    }

    [Fact]
    public async Task PayloadSchemaHostInjectsRequiredCustomFieldsWithNormalizedKeys()
    {
        ContractFieldMetadataDefinition entity = new()
        {
            Id = Guid.NewGuid(),
            Key = "sample-pii-classification",
            Name = "Sample PII Classification",
            IsActive = true,
            Versions =
            [
                new ContractFieldMetadataVersion
                {
                    VersionNumber = "1.1.0",
                    IsActive = true,
                    DefinitionJson = """
                        {
                          "key": "old-pii-key",
                          "version": "0.9.0",
                          "dataType": "string",
                          "appliesTo": ["events"],
                          "isRequired": true,
                          "isActive": true,
                          "validation": { "enum": ["none", "internal", "confidential"] }
                        }
                        """
                }
            ]
        };
        var host = new KnOwlPayloadSchemaDesignerHost(
            new EventInteractionStub(),
            new CommandInteractionStub(),
            new SchemaTypeInteractionStub(),
            new MetadataInteractionStub([entity]),
            new KnOwlButterMorphDraftStore(), authorizer: new KnOwl.Contracts.Authorization.KnOwlDevelopmentAuthorizer("Testing"));

        var result = await host.Load(new global::ButterMorph.Web.Razor.ButterMorphPayloadSchemaDesignerLoadRequest
        {
            ContextKey = KnOwlButterMorphContext.CommandCreateReplyDraft(Guid.NewGuid())
        });

        var field = Assert.Single(result.MetadataFields);
        Assert.Equal("sample-pii-classification", field.Key);
        Assert.Equal("1.1.0", field.Version);
        Assert.True(field.IsRequired);
        Assert.Equal("[\"Schema\"]", field.AppliesToJson);
    }

    [Fact]
    public async Task PayloadSchemaHostIncludesTemporalSystemTypesForDesigner()
    {
        var host = new KnOwlPayloadSchemaDesignerHost(
            new EventInteractionStub(),
            new CommandInteractionStub(),
            new SchemaTypeInteractionStub(),
            new MetadataInteractionStub(),
            new KnOwlButterMorphDraftStore(), authorizer: new KnOwl.Contracts.Authorization.KnOwlDevelopmentAuthorizer("Testing"));

        var result = await host.Load(new global::ButterMorph.Web.Razor.ButterMorphPayloadSchemaDesignerLoadRequest
        {
            ContextKey = KnOwlButterMorphContext.CommandCreateRequestDraft(Guid.NewGuid())
        });

        Assert.Contains(result.SchemaTypes, x => x.Name == "Date");
        Assert.Contains(result.SchemaTypes, x => x.Name == "DateTime");
        Assert.Contains(result.SchemaTypes, x => x.Name == "Time");
        Assert.Contains(result.SchemaTypes, x => x.Name == "TimeSpan");
    }

    [Fact]
    public async Task PayloadSchemaHostCreatesCommandUsingSchemaKeyWhenTopicMetadataIsMissing()
    {
        var commands = new CommandInteractionStub();
        var host = new KnOwlPayloadSchemaDesignerHost(
            new EventInteractionStub(),
            commands,
            new SchemaTypeInteractionStub(),
            new MetadataInteractionStub(),
            new KnOwlButterMorphDraftStore(), authorizer: new KnOwl.Contracts.Authorization.KnOwlDevelopmentAuthorizer("Testing"));

        var result = await host.Save(new global::ButterMorph.Web.Razor.ButterMorphPayloadSchemaDesignerSaveRequest
        {
            ContextKey = KnOwlButterMorphContext.CommandNew(),
            Definition = new PayloadSchemaDefinition
            {
                Key = "customer.register",
                Name = "Customer Register",
                Version = "1.0.0",
                Type = "object"
            }
        });

        Assert.True(result.Succeeded);
        var command = Assert.Single(commands.Created);
        Assert.Equal("customer.register", command.Key);
    }

    [Fact]
    public async Task PayloadSchemaHostUpdatesDraftEventVersionFromEditContext()
    {
        var versionId = Guid.NewGuid();
        var events = new EventInteractionStub
        {
            Version = new EventVersion
            {
                Id = versionId,
                Status = ContractVersionStatus.Draft,
                PayloadSchemaJson = "{\"key\":\"customer.created\",\"name\":\"Customer Created\",\"version\":\"1.0.0\",\"type\":\"object\",\"properties\":{}}",
                EventDefinition = new EventDefinition
                {
                    Id = Guid.NewGuid(),
                    Name = "Customer Created",
                    Key = "customer.created"
                }
, EventDefinitionId = Guid.NewGuid()            }
        };
        var host = new KnOwlPayloadSchemaDesignerHost(
            events,
            new CommandInteractionStub(),
            new SchemaTypeInteractionStub(),
            new MetadataInteractionStub(),
            new KnOwlButterMorphDraftStore(), authorizer: new KnOwl.Contracts.Authorization.KnOwlDevelopmentAuthorizer("Testing"));

        var result = await host.Save(new global::ButterMorph.Web.Razor.ButterMorphPayloadSchemaDesignerSaveRequest
        {
            ContextKey = KnOwlButterMorphContext.EditEventVersion(versionId),
            Definition = new PayloadSchemaDefinition
            {
                Key = "customer.updated",
                Name = "Customer Updated",
                Version = "1.0.0",
                VersionComment = "Adjusted draft",
                Type = "object"
            }
        });

        Assert.True(result.Succeeded);
        Assert.Equal(versionId, events.UpdatedVersionId);
        Assert.Contains("customer.updated", events.UpdatedPayloadSchemaJson, StringComparison.Ordinal);
        Assert.Equal("Adjusted draft", events.UpdatedComment);
    }

    [Fact]
    public async Task PayloadSchemaHostBlocksCommandEditWhenVersionIsNotDraft()
    {
        var versionId = Guid.NewGuid();
        var commands = new CommandInteractionStub
        {
            Version = new CommandVersion
            {
                Id = versionId,
                Status = ContractVersionStatus.Approved,
                PayloadSchemaJson = "{\"key\":\"customer.reserve\",\"name\":\"Reserve Customer\",\"version\":\"1.0.0\",\"type\":\"object\",\"properties\":{}}",
                ReplyPayloadSchemaJson = "{\"key\":\"customer.reserve.reply\",\"name\":\"Reserve Customer Reply\",\"version\":\"1.0.0\",\"type\":\"object\",\"properties\":{}}",
                CommandDefinition = new CommandDefinition
                {
                    Id = Guid.NewGuid(),
                    Name = "Reserve Customer",
                    Key = "customer.reserve"
                }
, CommandDefinitionId = Guid.NewGuid()            }
        };
        var host = new KnOwlPayloadSchemaDesignerHost(
            new EventInteractionStub(),
            commands,
            new SchemaTypeInteractionStub(),
            new MetadataInteractionStub(),
            new KnOwlButterMorphDraftStore(), authorizer: new KnOwl.Contracts.Authorization.KnOwlDevelopmentAuthorizer("Testing"));

        var result = await host.Save(new global::ButterMorph.Web.Razor.ButterMorphPayloadSchemaDesignerSaveRequest
        {
            ContextKey = KnOwlButterMorphContext.EditCommandVersionRequest(versionId),
            Definition = new PayloadSchemaDefinition
            {
                Key = "customer.reserve",
                Name = "Reserve Customer",
                Version = "1.0.0",
                Type = "object"
            }
        });

        Assert.False(result.Succeeded);
        Assert.Contains("Only draft command versions can be edited", result.Message, StringComparison.Ordinal);
        Assert.Null(commands.UpdatedVersionId);
    }

    [Fact]
    public async Task PayloadSchemaHostLoadsExistingEventAndCommandVersions()
    {
        var eventId = Guid.NewGuid();
        var eventVersionId = Guid.NewGuid();
        var commandId = Guid.NewGuid();
        var commandVersionId = Guid.NewGuid();
        var payloadDefinition = new PayloadSchemaDefinition
        {
            Key = "customer.created",
            Name = "Customer Created",
            Description = "Created",
            Version = "1.0.0",
            Type = "object"
        };
        var payloadJson = KnOwlButterMorphDefinitionMapper.GetSchemaJson(payloadDefinition);
        var events = new EventInteractionStub
        {
            Entity = new EventDefinition
            {
                Id = eventId,
                Name = "Customer Created",
                Key = "customer.created",
                Description = "Created event",
                Versions =
                [
                    new EventVersion
                    {
                        Id = eventVersionId,
                        VersionNumber = "1.0.0",
                        PayloadSchemaJson = payloadJson,
                        EventDefinition = new EventDefinition { Id = eventId, Name = "Customer Created", Key = "customer.created" }
, EventDefinitionId = eventId                    }
                ]
            },
            Version = new EventVersion
            {
                Id = eventVersionId,
                VersionNumber = "1.0.0",
                Comment = "Draft edit",
                PayloadSchemaJson = payloadJson,
                EventDefinition = new EventDefinition { Id = eventId, Name = "Customer Created", Key = "customer.created" }
, EventDefinitionId = eventId            }
        };
        var commands = new CommandInteractionStub
        {
            Entity = new CommandDefinition
            {
                Id = commandId,
                Name = "Create Customer",
                Key = "customer.create",
                Description = "Create command",
                Versions =
                [
                    new CommandVersion
                    {
                        Id = commandVersionId,
                        VersionNumber = "2.3.4",
                        PayloadSchemaJson = payloadJson,
                        ReplyPayloadSchemaJson = payloadJson,
                        CommandDefinition = new CommandDefinition { Id = commandId, Name = "Create Customer", Key = "customer.create" }
, CommandDefinitionId = commandId                    }
                ]
            },
            Version = new CommandVersion
            {
                Id = commandVersionId,
                VersionNumber = "2.3.4",
                Comment = "Command edit",
                PayloadSchemaJson = payloadJson,
                ReplyPayloadSchemaJson = payloadJson,
                CommandDefinition = new CommandDefinition { Id = commandId, Name = "Create Customer", Key = "customer.create" }
, CommandDefinitionId = commandId            }
        };
        var host = new KnOwlPayloadSchemaDesignerHost(
            events,
            commands,
            new SchemaTypeInteractionStub(),
            new MetadataInteractionStub(),
            new KnOwlButterMorphDraftStore(), authorizer: new KnOwl.Contracts.Authorization.KnOwlDevelopmentAuthorizer("Testing"));

        var newEvent = await host.Load(new global::ButterMorph.Web.Razor.ButterMorphPayloadSchemaDesignerLoadRequest { ContextKey = KnOwlButterMorphContext.EventVersion(eventId) });
        var editEvent = await host.Load(new global::ButterMorph.Web.Razor.ButterMorphPayloadSchemaDesignerLoadRequest { ContextKey = KnOwlButterMorphContext.EditEventVersion(eventVersionId) });
        var newCommand = await host.Load(new global::ButterMorph.Web.Razor.ButterMorphPayloadSchemaDesignerLoadRequest { ContextKey = KnOwlButterMorphContext.CommandVersion(commandId) });
        var editCommandRequest = await host.Load(new global::ButterMorph.Web.Razor.ButterMorphPayloadSchemaDesignerLoadRequest { ContextKey = KnOwlButterMorphContext.EditCommandVersionRequest(commandVersionId) });
        var newCommandReply = await host.Load(new global::ButterMorph.Web.Razor.ButterMorphPayloadSchemaDesignerLoadRequest { ContextKey = KnOwlButterMorphContext.CommandVersionReplyDraft(commandId) });
        var editCommandReply = await host.Load(new global::ButterMorph.Web.Razor.ButterMorphPayloadSchemaDesignerLoadRequest { ContextKey = KnOwlButterMorphContext.EditCommandVersionReply(commandVersionId) });

        Assert.Equal("Draft", newEvent.Definition.Version);
        Assert.Equal("Draft edit", editEvent.Definition.VersionComment);
        Assert.Equal("Draft", newCommand.Definition.Version);
        Assert.Equal("Command edit", editCommandRequest.Definition.VersionComment);
        Assert.Equal("Draft", newCommandReply.Version);
        Assert.Equal("Draft", editCommandReply.Definition.Version);
    }

    [Fact]
    public async Task PayloadSchemaHostSavesEventAndCommandVersionBranches()
    {
        var eventId = Guid.NewGuid();
        var commandId = Guid.NewGuid();
        var eventVersionId = Guid.NewGuid();
        var commandVersionId = Guid.NewGuid();
        var events = new EventInteractionStub
        {
            Entity = new EventDefinition { Id = eventId, Name = "Customer Created", Key = "customer.created" },
            Version = new EventVersion { Id = eventVersionId, Status = ContractVersionStatus.Draft , EventDefinitionId = eventId}
        };
        var commands = new CommandInteractionStub
        {
            Entity = new CommandDefinition { Id = commandId, Name = "Create Customer", Key = "customer.create" },
            Version = new CommandVersion
            {
                Id = commandVersionId,
                Status = ContractVersionStatus.Draft,
                PayloadSchemaJson = "{}",
                ReplyPayloadSchemaJson = "{}"
, CommandDefinitionId = commandId            }
        };
        var store = new KnOwlButterMorphDraftStore();
        var host = new KnOwlPayloadSchemaDesignerHost(
            events,
            commands,
            new SchemaTypeInteractionStub(),
            new MetadataInteractionStub(),
            store, authorizer: new KnOwl.Contracts.Authorization.KnOwlDevelopmentAuthorizer("Testing"));

        var missingEvent = await host.Save(CreatePayloadSave(KnOwlButterMorphContext.EventVersion(Guid.NewGuid()), "1.0.0"));
        events.VersionExistsResult = true;
        var duplicateEvent = await host.Save(CreatePayloadSave(KnOwlButterMorphContext.EventVersion(eventId), "1.0.0"));
        events.VersionExistsResult = false;
        var savedEvent = await host.Save(CreatePayloadSave(KnOwlButterMorphContext.EventVersion(eventId), "1.0.1"));
        var editedEvent = await host.Save(CreatePayloadSave(KnOwlButterMorphContext.EditEventVersion(eventVersionId), "1.0.1", "Edited"));

        var missingCommand = await host.Save(CreatePayloadSave(KnOwlButterMorphContext.CommandVersion(Guid.NewGuid()), "1.0.0"));
        commands.VersionExistsResult = true;
        var duplicateCommand = await host.Save(CreatePayloadSave(KnOwlButterMorphContext.CommandVersion(commandId), "1.0.0"));
        commands.VersionExistsResult = false;
        var savedCommand = await host.Save(CreatePayloadSave(KnOwlButterMorphContext.CommandVersion(commandId), "1.0.1"));
        var editedCommandRequest = await host.Save(CreatePayloadSave(KnOwlButterMorphContext.EditCommandVersionRequest(commandVersionId), "1.0.1", "Request"));
        Assert.True(editedCommandRequest.Succeeded);
        Assert.Contains("customer.created", commands.UpdatedRequestSchemaJson, StringComparison.Ordinal);
        var editedCommandReply = await host.Save(CreatePayloadSave(KnOwlButterMorphContext.EditCommandVersionReply(commandVersionId), "1.0.1", "Reply"));
        var capturedDraft = await host.Save(CreatePayloadSave("scratch-context", "1.0.0"));

        Assert.False(missingEvent.Succeeded);
        Assert.True(duplicateEvent.Succeeded);
        Assert.True(savedEvent.Succeeded);
        Assert.Equal(2, events.AddedVersions.Count);
        Assert.All(events.AddedVersions, x => Assert.Empty(x.VersionNumber));
        Assert.True(editedEvent.Succeeded);
        Assert.Equal("Edited", events.UpdatedComment);
        Assert.False(missingCommand.Succeeded);
        Assert.True(duplicateCommand.Succeeded);
        Assert.True(savedCommand.Succeeded);
        Assert.Equal(2, commands.AddedVersions.Count);
        Assert.All(commands.AddedVersions, x => Assert.Empty(x.VersionNumber));
        Assert.True(editedCommandReply.Succeeded);
        Assert.Contains("customer.created", commands.UpdatedReplySchemaJson, StringComparison.Ordinal);
        Assert.True(capturedDraft.Succeeded);
        Assert.Contains("customer.created", store.TakePayloadSchema("scratch-context"), StringComparison.Ordinal);
    }

    [Fact]
    public async Task PayloadSchemaHostRejectsNewEventWithoutName()
    {
        var result = await CreatePayloadSchemaHost().Save(CreatePayloadSave(KnOwlButterMorphContext.EventNew(), "1.0.0", name: string.Empty));

        Assert.False(result.Succeeded);
    }

    [Fact]
    public async Task PayloadSchemaHostCreatesNewEventWithoutAssignedVersion()
    {
        var result = await CreatePayloadSchemaHost().Save(CreatePayloadSave(KnOwlButterMorphContext.EventNew(), string.Empty));

        Assert.True(result.Succeeded);
    }

    [Fact]
    public async Task PayloadSchemaHostRejectsNewEventWithoutKey()
    {
        var result = await CreatePayloadSchemaHost().Save(CreatePayloadSave(KnOwlButterMorphContext.EventNew(), "1.0.0", key: "   "));

        Assert.False(result.Succeeded);
    }

    [Fact]
    public async Task PayloadSchemaHostRejectsNewEventWithOversizedKey()
    {
        var result = await CreatePayloadSchemaHost().Save(CreatePayloadSave(KnOwlButterMorphContext.EventNew(), "1.0.0", key: new string('a', 101)));

        Assert.False(result.Succeeded);
    }

    [Fact]
    public async Task PayloadSchemaHostCreatesNewEventWithSchemaKey()
    {
        var events = new EventInteractionStub();
        var host = CreatePayloadSchemaHost(events: events);

        var result = await host.Save(CreatePayloadSave(KnOwlButterMorphContext.EventNew(), "1.0.0", key: "customer.created"));

        Assert.True(result.Succeeded);
        Assert.Single(events.Created);
        Assert.Equal("customer.created", events.Created.Single().Key);
    }

    [Fact]
    public async Task PayloadSchemaHostRejectsNewCommandWithoutName()
    {
        var result = await CreatePayloadSchemaHost().Save(CreatePayloadSave(KnOwlButterMorphContext.CommandNew(), "1.0.0", name: string.Empty));

        Assert.False(result.Succeeded);
    }

    [Fact]
    public async Task PayloadSchemaHostCreatesNewCommandWithoutAssignedVersion()
    {
        var result = await CreatePayloadSchemaHost().Save(CreatePayloadSave(KnOwlButterMorphContext.CommandNew(), string.Empty));

        Assert.True(result.Succeeded);
    }

    [Fact]
    public async Task PayloadSchemaHostRejectsNewCommandWithOversizedKey()
    {
        var result = await CreatePayloadSchemaHost().Save(CreatePayloadSave(KnOwlButterMorphContext.CommandNew(), "1.0.0", key: new string('b', 101)));

        Assert.False(result.Succeeded);
    }

    [Fact]
    public async Task PayloadSchemaHostCreatesNewCommandWithSchemaKey()
    {
        var commands = new CommandInteractionStub();
        var host = CreatePayloadSchemaHost(commands: commands);

        var result = await host.Save(CreatePayloadSave(KnOwlButterMorphContext.CommandNew(), "1.0.0", key: "customer.create"));

        Assert.True(result.Succeeded);
        Assert.Single(commands.Created);
        Assert.Equal("customer.create", commands.Created.Single().Key);
    }

    [Fact]
    public void MapperFallsBackWhenSchemaDefinitionJsonIsInvalid()
    {
        var schemaEntity = new KnOwlSchemaTypeDefinition
        {
            Key = "legacy",
            Name = "Legacy Type",
            Description = "Legacy",
            IsSystem = false
        };
        var schemaFallback = KnOwlButterMorphDefinitionMapper.ToDefinition(schemaEntity, new SchemaTypeVersion
        {
            VersionNumber = "1.0.0",
            Comment = "Legacy",
            DefinitionJson = "{not-json"
        });

        Assert.Equal("legacy", schemaFallback.Key);
        Assert.Equal("{}", schemaFallback.JsonSchema);
    }

    [Fact]
    public void MapperCreatesMetadataFallbackWithoutVersion()
    {
        var metadataEntity = new ContractFieldMetadataDefinition
        {
            Key = "metadata",
            Name = "Metadata",
            Description = "Metadata",
            IsActive = true
        };

        var metadataFallback = KnOwlButterMorphDefinitionMapper.ToDefinition(metadataEntity);

        Assert.Equal("metadata", metadataFallback.Key);
        Assert.Equal("1.0.0", metadataFallback.Version);
    }

    [Fact]
    public void MapperCreatesMetadataFallbackWhenVersionJsonIsInvalid()
    {
        var metadataEntity = new ContractFieldMetadataDefinition
        {
            Key = "metadata",
            Name = "Metadata",
            Description = "Metadata",
            IsActive = true
        };

        var metadataInvalid = KnOwlButterMorphDefinitionMapper.ToDefinition(metadataEntity, new ContractFieldMetadataVersion
        {
            VersionNumber = "2.0.0",
            DefinitionJson = "{not-json",
            IsActive = true
        });

        Assert.Equal("metadata", metadataInvalid.Key);
    }

    [Fact]
    public void MapperAppliesDefaultScopeFallbacks()
    {
        Assert.Equal(["events", "commands"], KnOwlButterMorphDefinitionMapper.ToKnOwlScopes([]));
        Assert.Equal(["Schema"], KnOwlButterMorphDefinitionMapper.ToButterMorphScopes("[]"));
    }

    [Fact]
    public void MapperSerializesNestedCustomFieldDefinitions()
    {
        var customJson = KnOwlButterMorphDefinitionMapper.SerializeCustomFieldDefinition(new CustomFieldDefinition
        {
            Key = "node",
            Name = "Node",
            Version = "1.0.0",
            DataType = "object",
            IsActive = true,
            ChildrenDefinition = KnOwlButterMorphDefinitionMapper.ParseElement("""[{"key":"child"}]"""),
            ArrayItemDefinition = KnOwlButterMorphDefinitionMapper.ParseElement("""{"type":"string"}""")
        });

        Assert.Contains("\"childrenDefinition\":[", customJson, StringComparison.Ordinal);
        Assert.Contains("\"arrayItemDefinition\":{", customJson, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SchemaTypeDesignerHostExercisesCreateAndVersionBranches()
    {
        var typeId = Guid.NewGuid();
        var schemaTypes = new SchemaTypeInteractionStub
        {
            Types =
            [
                new KnOwlSchemaTypeDefinition
                {
                    Id = typeId,
                    Key = "customer",
                    Name = "Customer",
                    IsSystem = false,
                    Versions =
                    [
                        new SchemaTypeVersion
                        {
                            VersionNumber = "1.0.0",
                            IsActive = true,
                            DefinitionJson = KnOwlButterMorphDefinitionMapper.SerializeSchemaTypeDefinition(CreateSchemaTypeDefinition("customer", "1.0.0"))
                        }
                    ]
                }
            ]
        };
        schemaTypes.ActiveVersions = schemaTypes.Types.Single().Versions.ToList();
        var host = new KnOwlSchemaTypeDesignerHost(schemaTypes, authorizer: new KnOwl.Contracts.Authorization.KnOwlDevelopmentAuthorizer("Testing"));

        var loaded = await host.Load(new global::ButterMorph.Web.Razor.ButterMorphSchemaTypeDesignerLoadRequest { ContextKey = KnOwlButterMorphContext.NewTypeVersion(typeId) });
        schemaTypes.KeyExistsResult = true;
        var duplicate = await host.Save(CreateSchemaTypeSave(KnOwlButterMorphContext.NewType(), "customer", "1.0.0"));
        schemaTypes.KeyExistsResult = false;
        var created = await host.Save(CreateSchemaTypeSave(KnOwlButterMorphContext.NewType(), "address", string.Empty));
        schemaTypes.VersionExistsResult = true;
        var duplicateVersion = await host.Save(CreateSchemaTypeSave(KnOwlButterMorphContext.NewTypeVersion(typeId), "customer", "1.0.1"));
        schemaTypes.VersionExistsResult = false;
        var addedVersion = await host.Save(CreateSchemaTypeSave(KnOwlButterMorphContext.NewTypeVersion(typeId), "customer", "1.0.1"));
        var missingVersionTarget = await host.Save(CreateSchemaTypeSave(KnOwlButterMorphContext.NewTypeVersion(Guid.NewGuid()), "customer", "1.0.2"));
        schemaTypes.KeyExistsResult = true;
        var duplicateVersionKey = await host.Save(CreateSchemaTypeSave(KnOwlButterMorphContext.NewTypeVersion(typeId), "customer", "1.0.2"));
        schemaTypes.KeyExistsResult = false;
        schemaTypes.ThrowUpdateDefinition = true;
        var missingDuringUpdate = await host.Save(CreateSchemaTypeSave(KnOwlButterMorphContext.NewTypeVersion(typeId), "customer", "1.0.2"));

        Assert.Equal("1.0.1", loaded.Definition.Version);
        Assert.False(duplicate.Succeeded);
        Assert.True(created.Succeeded);
        Assert.Single(schemaTypes.Created);
        Assert.False(duplicateVersion.Succeeded);
        Assert.True(addedVersion.Succeeded);
        Assert.Single(schemaTypes.AddedVersions);
        Assert.False(missingVersionTarget.Succeeded);
        Assert.False(duplicateVersionKey.Succeeded);
        Assert.False(missingDuringUpdate.Succeeded);
    }

    [Fact]
    public async Task FieldMetadataDesignerHostExercisesCreateEditAndVersionBranches()
    {
        var fieldId = Guid.NewGuid();
        var metadata = new ContractFieldMetadataDefinition
        {
            Id = fieldId,
            Key = "trace-id",
            Name = "Trace Id",
            Description = "Trace",
            IsActive = true,
            Versions =
            [
                new ContractFieldMetadataVersion
                {
                    VersionNumber = "1.0.0",
                    IsActive = true,
                    DefinitionJson = KnOwlButterMorphDefinitionMapper.SerializeCustomFieldDefinition(CreateCustomFieldDefinition("trace-id", "1.0.0"))
                }
            ]
        };
        var fields = new MetadataInteractionStub([metadata]) { Entity = metadata };
        var host = new KnOwlFieldMetadataDesignerHost(fields, authorizer: new KnOwl.Contracts.Authorization.KnOwlDevelopmentAuthorizer("Testing"));

        var loadedEdit = await host.Load(new global::ButterMorph.Web.Razor.ButterMorphFieldMetadataDesignerLoadRequest { ContextKey = KnOwlButterMorphContext.EditMetadataField(fieldId) });
        var loadedNewVersion = await host.Load(new global::ButterMorph.Web.Razor.ButterMorphFieldMetadataDesignerLoadRequest { ContextKey = KnOwlButterMorphContext.NewMetadataFieldVersion(fieldId) });
        fields.KeyExistsResult = true;
        var duplicateCreate = await host.Save(CreateFieldSave(KnOwlButterMorphContext.NewMetadataField(), "trace-id", "1.0.0"));
        fields.KeyExistsResult = false;
        var created = await host.Save(CreateFieldSave(KnOwlButterMorphContext.NewMetadataField(), "correlation-id", string.Empty));
        var edited = await host.Save(CreateFieldSave(KnOwlButterMorphContext.EditMetadataField(fieldId), "trace-id", "1.0.0"));
        fields.VersionExistsResult = true;
        var duplicateVersion = await host.Save(CreateFieldSave(KnOwlButterMorphContext.NewMetadataFieldVersion(fieldId), "trace-id", "1.0.1"));
        fields.VersionExistsResult = false;
        var addedVersion = await host.Save(CreateFieldSave(KnOwlButterMorphContext.NewMetadataFieldVersion(fieldId), "trace-id", "1.0.1"));

        Assert.Equal("trace-id", loadedEdit.Definition.Key);
        Assert.Equal("1.0.1", loadedNewVersion.Definition.Version);
        Assert.False(duplicateCreate.Succeeded);
        Assert.True(created.Succeeded);
        Assert.Single(fields.Created);
        Assert.True(edited.Succeeded);
        Assert.False(duplicateVersion.Succeeded);
        Assert.True(addedVersion.Succeeded);
        Assert.Equal(2, fields.UpsertedVersions.Count);
    }

    [Fact]
    public async Task FieldMetadataDesignerHostCoversFailureAndVersionFallbackBranches()
    {
        var fieldId = Guid.NewGuid();
        var blankVersion = new ContractFieldMetadataDefinition
        {
            Id = fieldId,
            Key = "blank",
            Name = "Blank",
            Versions =
            [
                new ContractFieldMetadataVersion
                {
                    VersionNumber = string.Empty,
                    DefinitionJson = KnOwlButterMorphDefinitionMapper.SerializeCustomFieldDefinition(CreateCustomFieldDefinition("blank", string.Empty))
                }
            ]
        };
        var previewVersion = new ContractFieldMetadataDefinition
        {
            Id = Guid.NewGuid(),
            Key = "preview",
            Name = "Preview",
            Versions =
            [
                new ContractFieldMetadataVersion
                {
                    VersionNumber = "preview",
                    DefinitionJson = KnOwlButterMorphDefinitionMapper.SerializeCustomFieldDefinition(CreateCustomFieldDefinition("preview", "preview"))
                }
            ]
        };
        var fields = new MetadataInteractionStub([blankVersion, previewVersion]) { Entity = blankVersion };
        var host = new KnOwlFieldMetadataDesignerHost(fields, authorizer: new KnOwl.Contracts.Authorization.KnOwlDevelopmentAuthorizer("Testing"));

        var blankLoaded = await host.Load(new global::ButterMorph.Web.Razor.ButterMorphFieldMetadataDesignerLoadRequest
        {
            ContextKey = KnOwlButterMorphContext.NewMetadataFieldVersion(fieldId)
        });
        fields.Entity = previewVersion;
        var fallbackLoaded = await host.Load(new global::ButterMorph.Web.Razor.ButterMorphFieldMetadataDesignerLoadRequest
        {
            ContextKey = KnOwlButterMorphContext.NewMetadataFieldVersion(previewVersion.Id)
        });

        var missingVersion = await host.Save(CreateFieldSave(KnOwlButterMorphContext.NewMetadataFieldVersion(Guid.NewGuid()), "missing", "1.0.0"));
        var missingEdit = await host.Save(CreateFieldSave(KnOwlButterMorphContext.EditMetadataField(Guid.NewGuid()), "missing", "1.0.0"));

        fields.Entity = blankVersion;
        fields.KeyExistsResult = true;
        var duplicateVersionKey = await host.Save(CreateFieldSave(KnOwlButterMorphContext.NewMetadataFieldVersion(fieldId), "blank", "1.0.1"));
        var duplicateEditKey = await host.Save(CreateFieldSave(KnOwlButterMorphContext.EditMetadataField(fieldId), "blank", "1.0.0"));

        fields.KeyExistsResult = false;
        fields.ThrowUpdateDefinition = true;
        var failedVersionUpdate = await host.Save(CreateFieldSave(KnOwlButterMorphContext.NewMetadataFieldVersion(fieldId), "blank", "1.0.1"));
        var failedEditUpdate = await host.Save(CreateFieldSave(KnOwlButterMorphContext.EditMetadataField(fieldId), "blank", "1.0.0"));

        fields.ThrowUpdateDefinition = false;
        fields.ThrowGetById = true;
        var changedBeforeSave = await host.Save(CreateFieldSave(KnOwlButterMorphContext.EditMetadataField(fieldId), "blank", "1.0.0"));

        Assert.Equal("1.0.0", blankLoaded.Definition.Version);
        Assert.Equal("preview.1", fallbackLoaded.Definition.Version);
        Assert.False(missingVersion.Succeeded);
        Assert.Equal("Metadata field was not found.", missingVersion.Message);
        Assert.False(missingEdit.Succeeded);
        Assert.Equal("Metadata field was not found.", missingEdit.Message);
        Assert.False(duplicateVersionKey.Succeeded);
        Assert.Equal("A metadata field with this key already exists.", duplicateVersionKey.Message);
        Assert.False(duplicateEditKey.Succeeded);
        Assert.Equal("A metadata field with this key already exists.", duplicateEditKey.Message);
        Assert.False(failedVersionUpdate.Succeeded);
        Assert.Equal("Metadata field was not found.", failedVersionUpdate.Message);
        Assert.False(failedEditUpdate.Succeeded);
        Assert.Equal("Metadata field was not found.", failedEditUpdate.Message);
        Assert.False(changedBeforeSave.Succeeded);
        Assert.Contains("changed or was deleted", changedBeforeSave.Message);
    }

    [Fact]
    public async Task PayloadSchemaHostCoversEmptyAndFallbackLoadBranches()
    {
        var eventId = Guid.NewGuid();
        var eventVersionId = Guid.NewGuid();
        var commandId = Guid.NewGuid();
        var commandVersionId = Guid.NewGuid();
        var eventDefinition = new EventDefinition
        {
            Id = eventId,
            Key = "legacy-event",
            Name = "Legacy Event",
            Description = "Legacy event",
            Versions =
            [
                new EventVersion
                {
                    VersionNumber = "preview",
                    PayloadSchemaJson = "{}",
                    CreatedAtUtc = DateTime.UtcNow
, EventDefinitionId = eventId                }
            ]
        };
        var commandDefinition = new CommandDefinition
        {
            Id = commandId,
            Key = "legacy-command",
            Name = "Legacy Command",
            Description = "Legacy command",
            Versions =
            [
                new CommandVersion
                {
                    VersionNumber = "preview",
                    PayloadSchemaJson = "{}",
                    ReplyPayloadSchemaJson = "{}",
                    CreatedAtUtc = DateTime.UtcNow
, CommandDefinitionId = commandId                }
            ]
        };
        var dateType = new KnOwlSchemaTypeDefinition
        {
            Id = Guid.NewGuid(),
            Name = "Date",
            Key = "Date",
            IsSystem = true
        };
        var customerType = new KnOwlSchemaTypeDefinition
        {
            Id = Guid.NewGuid(),
            Name = "Customer",
            Key = "customer",
            IsSystem = false
        };
        var schemaTypes = new SchemaTypeInteractionStub
        {
            ActiveVersions =
            [
                new SchemaTypeVersion
                {
                    Id = Guid.NewGuid(),
                    SchemaTypeDefinitionId = dateType.Id,
                    SchemaTypeDefinition = dateType,
                    VersionNumber = "1.0.0",
                    DefinitionJson = KnOwlButterMorphDefinitionMapper.SerializeSchemaTypeDefinition(CreateSchemaTypeDefinition("Date", "1.0.0"))
                },
                new SchemaTypeVersion
                {
                    Id = Guid.NewGuid(),
                    SchemaTypeDefinitionId = customerType.Id,
                    SchemaTypeDefinition = customerType,
                    VersionNumber = "2.0.0",
                    DefinitionJson = KnOwlButterMorphDefinitionMapper.SerializeSchemaTypeDefinition(CreateSchemaTypeDefinition("customer", "2.0.0"))
                }
            ]
        };
        var host = new KnOwlPayloadSchemaDesignerHost(
            new EventInteractionStub
            {
                Entity = eventDefinition,
                Version = new EventVersion
                {
                    Id = eventVersionId,
                    VersionNumber = "preview",
                    PayloadSchemaJson = "{not-json",
                    EventDefinition = eventDefinition
, EventDefinitionId = eventId                }
            },
            new CommandInteractionStub
            {
                Entity = commandDefinition,
                Version = new CommandVersion
                {
                    Id = commandVersionId,
                    VersionNumber = "preview",
                    PayloadSchemaJson = string.Empty,
                    ReplyPayloadSchemaJson = string.Empty,
                    CommandDefinition = commandDefinition
, CommandDefinitionId = commandId                }
            },
            schemaTypes,
            new MetadataInteractionStub(),
            new KnOwlButterMorphDraftStore(), authorizer: new KnOwl.Contracts.Authorization.KnOwlDevelopmentAuthorizer("Testing"));

        var newEvent = await host.Load(new ButterMorphPayloadSchemaDesignerLoadRequest { ContextKey = KnOwlButterMorphContext.EventNew() });
        var newCommand = await host.Load(new ButterMorphPayloadSchemaDesignerLoadRequest { ContextKey = KnOwlButterMorphContext.CommandNew() });
        var commandCreateRequest = await host.Load(new ButterMorphPayloadSchemaDesignerLoadRequest { ContextKey = KnOwlButterMorphContext.CommandCreateRequestDraft(Guid.NewGuid()) });
        var commandCreateReply = await host.Load(new ButterMorphPayloadSchemaDesignerLoadRequest { ContextKey = KnOwlButterMorphContext.CommandCreateReplyDraft(Guid.NewGuid()) });
        var eventVersion = await host.Load(new ButterMorphPayloadSchemaDesignerLoadRequest { ContextKey = KnOwlButterMorphContext.EventVersion(eventId) });
        var eventEdit = await host.Load(new ButterMorphPayloadSchemaDesignerLoadRequest { ContextKey = KnOwlButterMorphContext.EditEventVersion(eventVersionId) });
        var commandVersion = await host.Load(new ButterMorphPayloadSchemaDesignerLoadRequest { ContextKey = KnOwlButterMorphContext.CommandVersion(commandId) });
        var commandRequest = await host.Load(new ButterMorphPayloadSchemaDesignerLoadRequest { ContextKey = KnOwlButterMorphContext.CommandVersionRequestDraft(commandId) });
        var commandRequestEdit = await host.Load(new ButterMorphPayloadSchemaDesignerLoadRequest { ContextKey = KnOwlButterMorphContext.EditCommandVersionRequest(commandVersionId) });
        var commandReplyEdit = await host.Load(new ButterMorphPayloadSchemaDesignerLoadRequest { ContextKey = KnOwlButterMorphContext.EditCommandVersionReply(commandVersionId) });

        Assert.Equal("Draft", newEvent.Version);
        Assert.Equal("Draft", newCommand.Version);
        Assert.Empty(commandCreateRequest.MetadataFields);
        Assert.Empty(commandCreateReply.MetadataFields);
        Assert.Equal("legacy-event", eventVersion.Key);
        Assert.Equal("Draft", eventVersion.Version);
        Assert.Equal("{not-json", eventEdit.JsonSchema);
        Assert.Equal("legacy-command", commandVersion.Key);
        Assert.Equal("Draft", commandVersion.Version);
        Assert.Equal("legacy-command", commandRequest.Key);
        Assert.Equal("Draft", commandRequest.Version);
        Assert.Equal(string.Empty, commandRequestEdit.JsonSchema);
        Assert.Equal("legacy-command.reply", commandReplyEdit.Key);
        Assert.Equal(string.Empty, commandReplyEdit.JsonSchema);
        Assert.Contains(commandRequest.SchemaTypes, x => x.TypeId == "customer" && !x.IsSystem);
        Assert.Contains(commandRequest.SchemaTypes, x => x.Name == "Date" && !x.IsSystem);
    }

    [Fact]
    public async Task PayloadSchemaHostCoversSaveFailuresForDraftEditsAndInvalidKeys()
    {
        var commandVersionId = Guid.NewGuid();
        var host = new KnOwlPayloadSchemaDesignerHost(
            new EventInteractionStub(),
            new CommandInteractionStub
            {
                Version = new CommandVersion
                {
                    Id = commandVersionId,
                    Status = ContractVersionStatus.Approved,
                    PayloadSchemaJson = "{}",
                    ReplyPayloadSchemaJson = "{}"
, CommandDefinitionId = Guid.NewGuid()                }
            },
            new SchemaTypeInteractionStub(),
            new MetadataInteractionStub(),
            new KnOwlButterMorphDraftStore(), authorizer: new KnOwl.Contracts.Authorization.KnOwlDevelopmentAuthorizer("Testing"));

        var missingEventVersion = await host.Save(CreatePayloadSave(KnOwlButterMorphContext.EditEventVersion(Guid.NewGuid()), "1.0.0"));
        var missingCommandRequest = await host.Save(CreatePayloadSave(KnOwlButterMorphContext.EditCommandVersionRequest(Guid.NewGuid()), "1.0.0"));
        var missingCommandReply = await host.Save(CreatePayloadSave(KnOwlButterMorphContext.EditCommandVersionReply(Guid.NewGuid()), "1.0.0"));
        var blockedCommandReply = await host.Save(CreatePayloadSave(KnOwlButterMorphContext.EditCommandVersionReply(commandVersionId), "1.0.0"));
        var commandMissingKey = await host.Save(CreatePayloadSave(KnOwlButterMorphContext.CommandNew(), "1.0.0", key: " "));

        Assert.False(missingEventVersion.Succeeded);
        Assert.Contains("not found", missingEventVersion.Message, StringComparison.OrdinalIgnoreCase);
        Assert.False(missingCommandRequest.Succeeded);
        Assert.Equal("Command version not found.", missingCommandRequest.Message);
        Assert.False(missingCommandReply.Succeeded);
        Assert.Equal("Command version not found.", missingCommandReply.Message);
        Assert.False(blockedCommandReply.Succeeded);
        Assert.Contains("Only draft command versions can be edited", blockedCommandReply.Message, StringComparison.Ordinal);
        Assert.False(commandMissingKey.Succeeded);
    }

    [Fact]
    public void MapperFallsBackWhenSchemaDefinitionJsonIsNull()
    {
        var schemaEntity = new KnOwlSchemaTypeDefinition
        {
            Key = "fallback",
            Name = "Fallback",
            Description = null
        };
        var nullSchema = KnOwlButterMorphDefinitionMapper.ToDefinition(schemaEntity, new SchemaTypeVersion
        {
            VersionNumber = "3.0.0",
            DefinitionJson = "null"
        });

        Assert.Equal("fallback", nullSchema.Key);
        Assert.Equal("3.0.0", nullSchema.Version);
    }

    [Fact]
    public void MapperFallsBackWhenMetadataDefinitionJsonIsNull()
    {
        var metadataEntity = new ContractFieldMetadataDefinition
        {
            Key = "metadata",
            Name = "Metadata",
            IsActive = false
        };
        var nullMetadata = KnOwlButterMorphDefinitionMapper.ToDefinition(metadataEntity, new ContractFieldMetadataVersion
        {
            DefinitionJson = "null",
            VersionNumber = "2.0.0"
        });

        Assert.Equal("metadata", nullMetadata.Key);
        Assert.False(nullMetadata.IsActive);
    }

    [Fact]
    public void MapperNormalizesEmptyAndArrayCustomFieldJson()
    {
        var emptyNormalized = InvokePrivateString("NormalizeCustomFieldDefinitionJson", string.Empty);
        var arrayNormalized = InvokePrivateString("NormalizeCustomFieldDefinitionJson", "[]");

        Assert.Equal("{}", emptyNormalized);
        Assert.Equal("[]", arrayNormalized);
    }

    [Fact]
    public void MapperKeepsInvalidNestedCustomFieldJsonAsText()
    {
        var nestedNormalized = InvokePrivateString(
            "NormalizeCustomFieldDefinitionJson",
            """{"validation":"","childrenDefinition":"1","arrayItemDefinition":"{bad}","dataType":"string"}""");

        Assert.Contains("\"validation\":\"\"", nestedNormalized, StringComparison.Ordinal);
    }

    [Fact]
    public void MapperParsesOnlyObjectDictionaries()
    {
        var emptyDictionary = InvokePrivateDictionary("ParseDictionary", "[]");
        var parsedDictionary = InvokePrivateDictionary("ParseDictionary", """{"minimum":1}""");

        Assert.Empty(emptyDictionary);
        Assert.Single(parsedDictionary);
    }

    [Fact]
    public void MapperReadsPayloadDefinitionsForSchemaViewer()
    {
        var json = JsonSerializer.Serialize(new PayloadSchemaDefinition
        {
            Key = "customer-created",
            Name = "Customer Created",
            Version = "1.0.0",
            Type = "object"
        });

        Assert.True(KnOwlButterMorphDefinitionMapper.TryReadPayloadDefinition(json, out var definition));
        Assert.Equal("customer-created", definition!.Key);
        Assert.False(KnOwlButterMorphDefinitionMapper.TryReadPayloadDefinition("{", out _));
    }

    [Fact]
    public void LanguageTypeMappingHostSerializesDocumentsAndBundles()
    {
        ButterMorphLanguageTypeMappingDocument document = new()
        {
            Key = " CSharp Main ",
            Name = " C# Main ",
            Description = " Main mappings ",
            Language = " CSharp "
        };
        ButterMorphLanguageTypeBundle bundle = new()
        {
            AssemblyId = " Sample.Contracts ",
            AssemblyKey = "",
            AssemblyDescription = " Shared DTOs ",
            AssemblyVersion = "",
            LanguageKey = ""
        };

        var mappingEntity = KnOwlLanguageTypeMappingHost.ToEntity(document);
        var bundleEntity = KnOwlLanguageTypeMappingHost.ToEntity(bundle);
        var persistedDocument = KnOwlLanguageTypeMappingHost.ReadMappingDocument(mappingEntity);
        var persistedBundle = KnOwlLanguageTypeMappingHost.ReadBundle(bundleEntity);

        Assert.Equal("csharp-main", mappingEntity.Key);
        Assert.Equal("csharp", mappingEntity.LanguageKey);
        Assert.Equal("csharp-main", persistedDocument!.Key);
        Assert.Equal("sample-contracts", bundleEntity.AssemblyKey);
        Assert.Equal("1.0.0", persistedBundle!.AssemblyVersion);
        Assert.Null(KnOwlLanguageTypeMappingHost.ReadMappingDocument(new LanguageTypeMappingDefinition { DocumentJson = "{" }));
        Assert.Null(KnOwlLanguageTypeMappingHost.ReadBundle(new LanguageTypeBundleDefinition { BundleJson = "{" }));
    }

    [Fact]
    public async Task LanguageTypeMappingHostLoadsCatalogDocumentsAndBundles()
    {
        KnOwlSchemaTypeDefinition schemaType = new()
        {
            Id = Guid.NewGuid(),
            Key = "customer-reference",
            Name = "Customer Reference",
            Description = "Customer lookup",
            IsSystem = false
        };
        SchemaTypeVersion version = new()
        {
            Id = Guid.NewGuid(),
            VersionNumber = "1.2.0",
            Comment = "Current",
            SchemaTypeDefinition = schemaType
        };
        var mapping = KnOwlLanguageTypeMappingHost.ToEntity(new ButterMorphLanguageTypeMappingDocument
        {
            Key = "csharp-main",
            Name = "C# Main",
            Language = "csharp"
        });
        var bundle = KnOwlLanguageTypeMappingHost.ToEntity(new ButterMorphLanguageTypeBundle
        {
            AssemblyId = "Contracts",
            AssemblyKey = "Contracts",
            AssemblyVersion = "1.0.0",
            LanguageKey = "csharp"
        });
        var host = new KnOwlLanguageTypeMappingHost(
            new SchemaTypeInteractionStub { ActiveVersions = [version] },
            new LanguageTypeMappingInteractionStub([mapping]),
            new LanguageTypeBundleInteractionStub([bundle]), authorizer: new KnOwl.Contracts.Authorization.KnOwlDevelopmentAuthorizer("Testing"));

        var result = await host.Load(new ButterMorphLanguageTypeMappingLoadRequest
        {
            ContextKey = "csharp-main",
            LanguageKey = "csharp"
        });

        Assert.Equal("csharp-main", result.ActiveDocumentKey);
        Assert.Single(result.Documents);
        var profile = Assert.Single(result.Profiles);
        Assert.Single(result.Bundles);
        Assert.Contains(profile.TypeMappings, mapping =>
            mapping.ButterMorphType == "integer" && mapping.LanguageType == "int");
        const string schema = """
            {"name":"Person","type":"object","properties":{"age":{"type":"integer","required":true}}}
            """;
        var generated = new CSharpLanguageAdapter().GenerateCode(
            new PayloadSchemaDefinition { Name = "Person" }, schema, profile);
        Assert.True(generated.Succeeded, string.Join("; ", generated.Diagnostics));
        Assert.Contains("int Age", generated.Code, StringComparison.Ordinal);
        var catalogItem = Assert.Single(result.ButterMorphTypes);
        Assert.Equal("customer-reference", catalogItem.Key);
        Assert.Equal("1.2.0", catalogItem.Version);
    }

    [Fact]
    public async Task LanguageTypeMappingHostPreservesExplicitIntegerMapping()
    {
        var mapping = KnOwlLanguageTypeMappingHost.ToEntity(new ButterMorphLanguageTypeMappingDocument
        {
            Key = "csharp-main",
            Language = "csharp",
            Mappings = [new ButterMorphLanguageTypeMappingDocumentEntry
            {
                ButterMorph = new ButterMorphLanguageTypeReference { Key = "integer", Version = "builtin" },
                TargetLanguage = new ButterMorphLanguageTypeReference { Key = "long", Reference = "long" }
            }]
        });
        var host = new KnOwlLanguageTypeMappingHost(
            new SchemaTypeInteractionStub(),
            new LanguageTypeMappingInteractionStub([mapping]),
            new LanguageTypeBundleInteractionStub(), authorizer: new KnOwl.Contracts.Authorization.KnOwlDevelopmentAuthorizer("Testing"));

        var result = await host.Load(new ButterMorphLanguageTypeMappingLoadRequest
        {
            ContextKey = "csharp-main",
            LanguageKey = "csharp"
        });

        var integerMapping = Assert.Single(Assert.Single(result.Profiles).TypeMappings);
        Assert.Equal("long", integerMapping.LanguageType);
    }

    [Fact]
    public async Task LanguageTypeMappingHostSavesDocumentsThroughApplicationService()
    {
        LanguageTypeMappingInteractionStub mappings = new();
        var host = new KnOwlLanguageTypeMappingHost(
            new SchemaTypeInteractionStub(),
            mappings,
            new LanguageTypeBundleInteractionStub(), authorizer: new KnOwl.Contracts.Authorization.KnOwlDevelopmentAuthorizer("Testing"));

        var result = await host.SaveProfile(new ButterMorphLanguageTypeMappingSaveRequest
        {
            Document = new ButterMorphLanguageTypeMappingDocument
            {
                Key = " Custom Map ",
                Name = "Custom Map",
                Language = " CSharp "
            }
        });

        Assert.True(result.Succeeded);
        var saved = Assert.Single(mappings.Upserted);
        Assert.Equal("custom-map", saved.Key);
        Assert.Equal("csharp", saved.LanguageKey);
        Assert.Equal("custom-map", result.Document!.Key);
    }

    [Fact]
    public async Task PayloadSchemaViewerHostLoadsEventCommandAndArtifactSchemas()
    {
        var eventVersionId = Guid.NewGuid();
        var commandVersionId = Guid.NewGuid();
        var artifactId = Guid.NewGuid();
        var eventJson = """{"key":"event-schema","name":"Event","version":"1.0.0","type":"object"}""";
        var requestJson = """{"key":"request-schema","name":"Request","version":"1.0.0","type":"object"}""";
        var replyJson = """{"key":"reply-schema","name":"Reply","version":"1.0.0","type":"object"}""";
        ContractArtifact artifact = new()
        {
            Id = artifactId,
            DefinitionId = Guid.NewGuid(),
            ArtifactType = ContractArtifactType.Command,
            PayloadSchemaJson = CommandArtifactPayloadDocument.Compose(requestJson, replyJson)
        };
        var host = new KnOwlPayloadSchemaViewerHost(
            new EventInteractionStub { Version = new EventVersion { Id = eventVersionId, PayloadSchemaJson = eventJson , EventDefinitionId = Guid.NewGuid()} },
            new CommandInteractionStub { Version = new CommandVersion { Id = commandVersionId, PayloadSchemaJson = requestJson, ReplyPayloadSchemaJson = replyJson , CommandDefinitionId = Guid.NewGuid()} },
            new ContractArtifactRepositoryStub([artifact]), authorizer: new KnOwl.Contracts.Authorization.KnOwlDevelopmentAuthorizer("Testing"));

        var eventResult = await host.Load(new ButterMorphPayloadSchemaViewerLoadRequest { ContextKey = KnOwlButterMorphContext.ViewEventVersion(eventVersionId) });
        var commandRequestResult = await host.Load(new ButterMorphPayloadSchemaViewerLoadRequest { ContextKey = KnOwlButterMorphContext.ViewCommandVersionRequest(commandVersionId) });
        var commandReplyResult = await host.Load(new ButterMorphPayloadSchemaViewerLoadRequest { ContextKey = KnOwlButterMorphContext.ViewCommandVersionReply(commandVersionId) });
        var artifactReplyResult = await host.Load(new ButterMorphPayloadSchemaViewerLoadRequest { ContextKey = KnOwlButterMorphContext.ViewArtifact(artifactId, "reply") });

        Assert.Equal("event-schema", eventResult.Definition!.Key);
        Assert.Equal("request-schema", commandRequestResult.Definition!.Key);
        Assert.Equal("reply-schema", commandReplyResult.Definition!.Key);
        Assert.Equal("reply-schema", artifactReplyResult.Definition!.Key);
    }

    [Fact]
    public async Task PayloadSchemaViewerHostReturnsMessageForUnknownContext()
    {
        var host = new KnOwlPayloadSchemaViewerHost(
            new EventInteractionStub(),
            new CommandInteractionStub(),
            new ContractArtifactRepositoryStub(), authorizer: new KnOwl.Contracts.Authorization.KnOwlDevelopmentAuthorizer("Testing"));

        var result = await host.Load(new ButterMorphPayloadSchemaViewerLoadRequest { ContextKey = "unknown" });

        Assert.Equal("{}", result.JsonSchema);
        Assert.Contains("not recognized", result.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void ButterMorphDesignerRegistrationCopiesLightAndDarkThemePalettes()
    {
        ServiceCollection services = new();
        services.AddSingleton<IEventInteractionService>(new EventInteractionStub());
        services.AddSingleton<ICommandInteractionService>(new CommandInteractionStub());
        services.AddSingleton<ISchemaTypeInteractionService>(new SchemaTypeInteractionStub());
        services.AddSingleton<IContractFieldMetadataInteractionService>(new MetadataInteractionStub());
        services.AddSingleton<ILanguageTypeMappingInteractionService>(new LanguageTypeMappingInteractionStub());
        services.AddSingleton<ILanguageTypeBundleInteractionService>(new LanguageTypeBundleInteractionStub());
        services.AddSingleton<IContractArtifactRepository>(new ContractArtifactRepositoryStub());

        var theme = new KnOwl.ControlPlane.WebUI.KnOwlControlPlaneThemeOptions
        {
            Mode = KnOwl.ControlPlane.WebUI.KnOwlThemeMode.Dark
        };
        theme.Light.PrimaryColor = "#123456";
        theme.Dark.PrimaryHoverColor = "#abcdef";

        services.AddKnOwlButterMorphDesigner(theme);
        using var provider = services.BuildServiceProvider();
        var designerTheme = new ButterMorphDesignerThemeOptions();
        typeof(KnOwl.ControlPlane.WebUI.ButterMorph.ServiceCollectionExtensions)
            .GetMethod("ConfigureDesignerTheme", BindingFlags.NonPublic | BindingFlags.Static)!
            .Invoke(null, [designerTheme, theme]);

        Assert.NotNull(provider.GetRequiredService<KnOwlButterMorphDraftStore>());
        Assert.Contains(provider.GetServices<IHostedService>(), service => service is KnOwlButterMorphDraftStoreCleanupService);
        Assert.IsType<KnOwlSchemaTypeDesignerHost>(provider.GetRequiredService<IButterMorphSchemaTypeDesignerHost>());
        Assert.IsType<KnOwlFieldMetadataDesignerHost>(provider.GetRequiredService<IButterMorphFieldMetadataDesignerHost>());
        Assert.IsType<KnOwlPayloadSchemaDesignerHost>(provider.GetRequiredService<IButterMorphPayloadSchemaDesignerHost>());
        Assert.IsType<KnOwlPayloadSchemaViewerHost>(provider.GetRequiredService<IButterMorphPayloadSchemaViewerHost>());
        Assert.IsType<KnOwlLanguageTypeMappingHost>(provider.GetRequiredService<IButterMorphLanguageTypeMappingHost>());
        Assert.Equal(ButterMorphDesignerThemeMode.Dark, designerTheme.DefaultMode);
        Assert.Equal("#123456", designerTheme.Light.PrimaryColor);
        Assert.Equal("#abcdef", designerTheme.Dark.PrimaryHoverColor);
        Assert.Equal("#abcdef", designerTheme.Dark.PrimaryDarkColor);
    }

    private static global::ButterMorph.Web.Razor.ButterMorphPayloadSchemaDesignerSaveRequest CreatePayloadSave(
        string contextKey,
        string version,
        string? comment = null,
        string key = "customer.created",
        string name = "Customer Created")
    {
        PayloadSchemaDefinition definition = new()
        {
            Key = key,
            Name = name,
            Description = "Payload",
            Version = version,
            VersionComment = comment ?? string.Empty,
            Type = "object"
        };

        return new global::ButterMorph.Web.Razor.ButterMorphPayloadSchemaDesignerSaveRequest
        {
            ContextKey = contextKey,
            Definition = definition
        };
    }

    private static KnOwlPayloadSchemaDesignerHost CreatePayloadSchemaHost(
        EventInteractionStub? events = null,
        CommandInteractionStub? commands = null,
        SchemaTypeInteractionStub? schemaTypes = null,
        MetadataInteractionStub? metadata = null,
        KnOwlButterMorphDraftStore? store = null)
        => new(
            events ?? new EventInteractionStub(),
            commands ?? new CommandInteractionStub(),
            schemaTypes ?? new SchemaTypeInteractionStub(),
            metadata ?? new MetadataInteractionStub(),
            store ?? new KnOwlButterMorphDraftStore(),
            authorizer: new KnOwl.Contracts.Authorization.KnOwlDevelopmentAuthorizer("Testing"));

    private static string InvokePrivateString(string methodName, string value)
        => (string)typeof(KnOwlButterMorphDefinitionMapper)
            .GetMethod(methodName, BindingFlags.NonPublic | BindingFlags.Static)!
            .Invoke(null, [value])!;

    private static IReadOnlyDictionary<string, JsonElement> InvokePrivateDictionary(string methodName, string value)
        => (IReadOnlyDictionary<string, JsonElement>)typeof(KnOwlButterMorphDefinitionMapper)
            .GetMethod(methodName, BindingFlags.NonPublic | BindingFlags.Static)!
            .Invoke(null, [value])!;

    private static ButterMorphSchemaTypeDefinition CreateSchemaTypeDefinition(string key, string version)
        => new()
        {
            Key = key,
            Name = key,
            Description = "Type",
            Version = version,
            BaseType = "object",
            Schema = KnOwlButterMorphDefinitionMapper.ParseElement("""{"type":"object"}"""),
            JsonSchema = """{"type":"object"}"""
        };

    private static global::ButterMorph.Web.Razor.ButterMorphSchemaTypeDesignerSaveRequest CreateSchemaTypeSave(string contextKey, string key, string version)
        => new()
        {
            ContextKey = contextKey,
            Definition = CreateSchemaTypeDefinition(key, version)
        };

    private static CustomFieldDefinition CreateCustomFieldDefinition(string key, string version)
        => new()
        {
            Key = key,
            Name = key,
            Description = "Field",
            Version = version,
            VersionComment = "Field version",
            DataType = "string",
            AppliesTo = ["Schema"],
            IsActive = true
        };

    private static global::ButterMorph.Web.Razor.ButterMorphFieldMetadataDesignerSaveRequest CreateFieldSave(string contextKey, string key, string version)
        => new()
        {
            ContextKey = contextKey,
            Definition = CreateCustomFieldDefinition(key, version)
        };

    private sealed class EventInteractionStub : IEventInteractionService
    {
        public EventDefinition? Entity { get; init; }
        public EventVersion? Version { get; init; }
        public bool VersionExistsResult { get; set; }
        public List<EventDefinition> Created { get; } = [];
        public List<EventVersion> AddedVersions { get; } = [];
        public Guid? UpdatedVersionId { get; private set; }
        public string? UpdatedPayloadSchemaJson { get; private set; }
        public string? UpdatedComment { get; private set; }

        public Task<IReadOnlyList<EventDefinition>> GetAll(CancellationToken cancellationToken = default) => Task.FromResult<IReadOnlyList<EventDefinition>>([]);
        public Task<EventDefinition?> GetById(Guid id, bool includeVersions = false, CancellationToken cancellationToken = default) => Task.FromResult(Entity?.Id == id ? Entity : null);
        public Task<EventVersion?> GetVersionById(Guid versionId, CancellationToken cancellationToken = default) => Task.FromResult(Version?.Id == versionId ? Version : null);
        public Task<bool> VersionExists(Guid eventId, string versionNumber, CancellationToken cancellationToken = default) => Task.FromResult(VersionExistsResult);
        public Task Create(EventDefinition eventDefinition, CancellationToken cancellationToken = default) { Created.Add(eventDefinition); return Task.CompletedTask; }
        public Task UpdateDefinition(Guid id, string name, string? description, DateTime updatedAtUtc, CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task AddVersion(Guid eventId, EventVersion version, CancellationToken cancellationToken = default) { AddedVersions.Add(version); return Task.CompletedTask; }
        public Task UpdateDraftVersion(Guid versionId, string payloadSchemaJson, string? comment, DateTime updatedAtUtc, CancellationToken cancellationToken = default)
        {
            if (Version is null || Version.Id != versionId)
            {
                throw new KeyNotFoundException($"Event version '{versionId}' was not found.");
            }

            if (Version.Status != ContractVersionStatus.Draft)
            {
                throw new InvalidOperationException("Only draft event versions can be edited.");
            }

            UpdatedVersionId = versionId;
            UpdatedPayloadSchemaJson = payloadSchemaJson;
            UpdatedComment = comment;
            return Task.CompletedTask;
        }

        public Task Delete(Guid id, CancellationToken cancellationToken = default) => Task.CompletedTask;
    }

    private sealed class CommandInteractionStub : ICommandInteractionService
    {
        public CommandDefinition? Entity { get; init; }
        public CommandVersion? Version { get; init; }
        public bool VersionExistsResult { get; set; }
        public List<CommandDefinition> Created { get; } = [];
        public List<CommandVersion> AddedVersions { get; } = [];
        public Guid? UpdatedVersionId { get; private set; }
        public string? UpdatedRequestSchemaJson { get; private set; }
        public string? UpdatedReplySchemaJson { get; private set; }
        public string? UpdatedComment { get; private set; }

        public Task<IReadOnlyList<CommandDefinition>> GetAll(CancellationToken cancellationToken = default) => Task.FromResult<IReadOnlyList<CommandDefinition>>([]);
        public Task<CommandDefinition?> GetById(Guid id, bool includeVersions = false, CancellationToken cancellationToken = default) => Task.FromResult(Entity?.Id == id ? Entity : null);
        public Task<CommandVersion?> GetVersionById(Guid versionId, CancellationToken cancellationToken = default) => Task.FromResult(Version?.Id == versionId ? Version : null);
        public Task<bool> VersionExists(Guid commandId, string versionNumber, CancellationToken cancellationToken = default) => Task.FromResult(VersionExistsResult);
        public Task Create(CommandDefinition commandDefinition, CancellationToken cancellationToken = default)
        {
            Created.Add(commandDefinition);
            return Task.CompletedTask;
        }
        public Task UpdateDefinition(Guid id, string name, string? description, DateTime updatedAtUtc, CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task AddVersion(Guid commandId, CommandVersion version, CancellationToken cancellationToken = default) { AddedVersions.Add(version); return Task.CompletedTask; }
        public Task UpdateDraftVersion(Guid versionId, string requestSchemaJson, string? replySchemaJson, string? comment, DateTime updatedAtUtc, CancellationToken cancellationToken = default)
        {
            if (Version is null || Version.Id != versionId)
            {
                throw new KeyNotFoundException($"Command version '{versionId}' was not found.");
            }

            if (Version.Status != ContractVersionStatus.Draft)
            {
                throw new InvalidOperationException("Only draft command versions can be edited.");
            }

            UpdatedVersionId = versionId;
            UpdatedRequestSchemaJson = requestSchemaJson;
            UpdatedReplySchemaJson = replySchemaJson;
            UpdatedComment = comment;
            return Task.CompletedTask;
        }

        public Task Delete(Guid id, CancellationToken cancellationToken = default) => Task.CompletedTask;
    }

    private sealed class SchemaTypeInteractionStub : ISchemaTypeInteractionService
    {
        public IReadOnlyList<KnOwlSchemaTypeDefinition> Types { get; init; } = [];
        public IReadOnlyList<SchemaTypeVersion> ActiveVersions { get; set; } = [];
        public bool KeyExistsResult { get; set; }
        public bool VersionExistsResult { get; set; }
        public bool ThrowUpdateDefinition { get; set; }
        public List<KnOwlSchemaTypeDefinition> Created { get; } = [];
        public List<SchemaTypeVersion> AddedVersions { get; } = [];

        public Task<IReadOnlyList<KnOwlSchemaTypeDefinition>> GetAll(CancellationToken cancellationToken = default) => Task.FromResult(Types);
        public Task<IReadOnlyList<SchemaTypeVersion>> GetActiveVersions(CancellationToken cancellationToken = default) => Task.FromResult(ActiveVersions);
        public Task<KnOwlSchemaTypeDefinition?> GetById(Guid id, bool includeVersions = false, CancellationToken cancellationToken = default) => Task.FromResult(Types.FirstOrDefault(x => x.Id == id));
        public Task<SchemaTypeVersion?> GetVersionById(Guid versionId, CancellationToken cancellationToken = default) => Task.FromResult(Types.SelectMany(x => x.Versions).FirstOrDefault(x => x.Id == versionId));
        public Task<bool> KeyExists(string key, Guid? excludingId = null, CancellationToken cancellationToken = default) => Task.FromResult(KeyExistsResult);
        public Task<bool> VersionExists(Guid typeId, string versionNumber, CancellationToken cancellationToken = default) => Task.FromResult(VersionExistsResult);
        public Task Create(KnOwlSchemaTypeDefinition schemaType, CancellationToken cancellationToken = default) { Created.Add(schemaType); return Task.CompletedTask; }
        public Task UpdateDefinition(Guid id, string key, string name, string? description, bool isActive, DateTime updatedAtUtc, CancellationToken cancellationToken = default)
        {
            if (ThrowUpdateDefinition)
            {
                throw new KeyNotFoundException("missing schema type");
            }

            return Task.CompletedTask;
        }
        public Task AddVersion(Guid typeId, SchemaTypeVersion version, CancellationToken cancellationToken = default) { AddedVersions.Add(version); return Task.CompletedTask; }
        public Task SetVersionActive(Guid typeId, Guid versionId, bool isActive, DateTime updatedAtUtc, CancellationToken cancellationToken = default) => Task.CompletedTask;
    }

    private sealed class MetadataInteractionStub(IReadOnlyList<ContractFieldMetadataDefinition>? active = null) : IContractFieldMetadataInteractionService
    {
        private readonly IReadOnlyList<ContractFieldMetadataDefinition> _active = active ?? [];
        public ContractFieldMetadataDefinition? Entity { get; set; }
        public bool KeyExistsResult { get; set; }
        public bool VersionExistsResult { get; set; }
        public bool ThrowGetById { get; set; }
        public bool ThrowUpdateDefinition { get; set; }
        public List<ContractFieldMetadataDefinition> Created { get; } = [];
        public List<ContractFieldMetadataVersion> UpsertedVersions { get; } = [];

        public Task<IReadOnlyList<ContractFieldMetadataDefinition>> GetAll(CancellationToken cancellationToken = default) => Task.FromResult<IReadOnlyList<ContractFieldMetadataDefinition>>([]);
        public Task<IReadOnlyList<ContractFieldMetadataDefinition>> GetActive(CancellationToken cancellationToken = default) => Task.FromResult(_active);
        public Task<ContractFieldMetadataDefinition?> GetById(Guid id, bool includeVersions = false, CancellationToken cancellationToken = default)
        {
            if (ThrowGetById)
            {
                throw new KeyNotFoundException("missing metadata field");
            }

            return Task.FromResult(Entity?.Id == id ? Entity : _active.FirstOrDefault(x => x.Id == id));
        }

        public Task<bool> KeyExists(string key, Guid? excludingId = null, CancellationToken cancellationToken = default) => Task.FromResult(KeyExistsResult);
        public Task<bool> VersionExists(Guid metadataFieldId, string versionNumber, CancellationToken cancellationToken = default) => Task.FromResult(VersionExistsResult);
        public Task Create(ContractFieldMetadataDefinition metadataField, CancellationToken cancellationToken = default) { Created.Add(metadataField); return Task.CompletedTask; }
        public Task UpdateDefinition(Guid id, string key, string name, string? description, bool isActive, DateTime updatedAtUtc, CancellationToken cancellationToken = default)
        {
            if (ThrowUpdateDefinition)
            {
                throw new KeyNotFoundException("missing metadata field");
            }

            return Task.CompletedTask;
        }

        public Task UpsertVersion(Guid metadataFieldId, ContractFieldMetadataVersion version, CancellationToken cancellationToken = default) { UpsertedVersions.Add(version); return Task.CompletedTask; }
        public Task SetVersionActive(Guid metadataFieldId, Guid versionId, bool isActive, DateTime updatedAtUtc, CancellationToken cancellationToken = default) => Task.CompletedTask;
    }

    private sealed class LanguageTypeMappingInteractionStub(IReadOnlyList<LanguageTypeMappingDefinition>? active = null) : ILanguageTypeMappingInteractionService
    {
        private readonly List<LanguageTypeMappingDefinition> _items = [.. active ?? []];
        public List<LanguageTypeMappingDefinition> Upserted { get; } = [];

        public Task<IReadOnlyList<LanguageTypeMappingDefinition>> GetAll(CancellationToken cancellationToken = default) => Task.FromResult<IReadOnlyList<LanguageTypeMappingDefinition>>(_items);
        public Task<IReadOnlyList<LanguageTypeMappingDefinition>> GetActive(CancellationToken cancellationToken = default) => Task.FromResult<IReadOnlyList<LanguageTypeMappingDefinition>>(_items.Where(x => x.IsActive).ToArray());
        public Task<LanguageTypeMappingDefinition?> GetById(Guid id, CancellationToken cancellationToken = default) => Task.FromResult(_items.FirstOrDefault(x => x.Id == id));
        public Task<LanguageTypeMappingDefinition?> GetByKey(string key, CancellationToken cancellationToken = default) => Task.FromResult(_items.FirstOrDefault(x => x.Key == key));
        public Task Upsert(LanguageTypeMappingDefinition mapping, CancellationToken cancellationToken = default)
        {
            Upserted.Add(mapping);
            _items.RemoveAll(x => x.Key == mapping.Key);
            _items.Add(mapping);
            return Task.CompletedTask;
        }

        public Task SetActive(Guid id, bool isActive, DateTime updatedAtUtc, CancellationToken cancellationToken = default)
        {
            var item = _items.FirstOrDefault(x => x.Id == id);
            if (item is not null)
            {
                item.IsActive = isActive;
                item.UpdatedAtUtc = updatedAtUtc;
            }

            return Task.CompletedTask;
        }
    }

    private sealed class LanguageTypeBundleInteractionStub(IReadOnlyList<LanguageTypeBundleDefinition>? active = null) : ILanguageTypeBundleInteractionService
    {
        private readonly List<LanguageTypeBundleDefinition> _items = [.. active ?? []];
        public List<LanguageTypeBundleDefinition> Upserted { get; } = [];

        public Task<IReadOnlyList<LanguageTypeBundleDefinition>> GetAll(CancellationToken cancellationToken = default) => Task.FromResult<IReadOnlyList<LanguageTypeBundleDefinition>>(_items);
        public Task<IReadOnlyList<LanguageTypeBundleDefinition>> GetActive(CancellationToken cancellationToken = default) => Task.FromResult<IReadOnlyList<LanguageTypeBundleDefinition>>(_items.Where(x => x.IsActive).ToArray());
        public Task<LanguageTypeBundleDefinition?> GetById(Guid id, CancellationToken cancellationToken = default) => Task.FromResult(_items.FirstOrDefault(x => x.Id == id));
        public Task<LanguageTypeBundleDefinition?> GetByAssemblyId(string assemblyId, CancellationToken cancellationToken = default) => Task.FromResult(_items.FirstOrDefault(x => x.AssemblyId == assemblyId));
        public Task Upsert(LanguageTypeBundleDefinition bundle, CancellationToken cancellationToken = default)
        {
            Upserted.Add(bundle);
            _items.RemoveAll(x => x.AssemblyId == bundle.AssemblyId);
            _items.Add(bundle);
            return Task.CompletedTask;
        }

        public Task SetActive(Guid id, bool isActive, DateTime updatedAtUtc, CancellationToken cancellationToken = default)
        {
            var item = _items.FirstOrDefault(x => x.Id == id);
            if (item is not null)
            {
                item.IsActive = isActive;
                item.UpdatedAtUtc = updatedAtUtc;
            }

            return Task.CompletedTask;
        }
    }

    private sealed class ContractArtifactRepositoryStub(IReadOnlyList<ContractArtifact>? artifacts = null) : IContractArtifactRepository
    {
        private readonly List<ContractArtifact> _artifacts = [.. artifacts ?? []];

        public Task<IReadOnlyList<ContractArtifact>> GetAll(CancellationToken cancellationToken = default) => Task.FromResult<IReadOnlyList<ContractArtifact>>(_artifacts);
        public Task<IReadOnlyList<ContractArtifact>> GetDeployed(CancellationToken cancellationToken = default) => Task.FromResult<IReadOnlyList<ContractArtifact>>(_artifacts);
        public Task<ContractArtifact?> GetById(Guid id, CancellationToken cancellationToken = default) => Task.FromResult(_artifacts.FirstOrDefault(x => x.Id == id));
        public Task<IReadOnlyList<ContractArtifact>> GetByIds(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken = default) => Task.FromResult<IReadOnlyList<ContractArtifact>>(_artifacts.Where(x => ids.Contains(x.Id)).ToArray());
        public Task<ContractArtifact?> GetBySourceVersion(ContractArtifactType artifactType, Guid versionId, CancellationToken cancellationToken = default) => Task.FromResult(_artifacts.FirstOrDefault(x => x.ArtifactType == artifactType && x.VersionId == versionId));
        public Task<ContractArtifact?> GetByIdentity(ContractArtifactType artifactType, string topic, string versionNumber, CancellationToken cancellationToken = default) => Task.FromResult(_artifacts.FirstOrDefault(x => x.ArtifactType == artifactType && x.ContractKey == topic && x.VersionNumber == versionNumber));
        public Task<ContractArtifact?> GetDeployedByIdentity(ContractArtifactType artifactType, string topic, string versionNumber, CancellationToken cancellationToken = default) => Task.FromResult(_artifacts.FirstOrDefault(x => x.ArtifactType == artifactType && x.ContractKey == topic && x.VersionNumber == versionNumber));
        public Task<ContractArtifact?> GetLatestDeployed(ContractArtifactType artifactType, string topic, CancellationToken cancellationToken = default) => Task.FromResult(_artifacts.FirstOrDefault(x => x.ArtifactType == artifactType && x.ContractKey == topic));
        public Task Create(ContractArtifact artifact, CancellationToken cancellationToken = default)
        {
            _artifacts.Add(artifact);
            return Task.CompletedTask;
        }
    }

    private sealed class MutableTimeProvider(DateTimeOffset utcNow) : TimeProvider
    {
        private DateTimeOffset currentUtcNow = utcNow;

        public override DateTimeOffset GetUtcNow() => currentUtcNow;

        public void Advance(TimeSpan elapsed) => currentUtcNow = currentUtcNow.Add(elapsed);
    }
}





