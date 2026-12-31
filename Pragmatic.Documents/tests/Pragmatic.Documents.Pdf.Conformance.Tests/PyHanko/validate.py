"""Validates every signature of a PDF with pyHanko, offline, against one trusted root, and prints one JSON object per line.

Usage: validate.py FILE ROOT MODE, where MODE is one of
  basic  the signature itself: intact, valid, trusted (revocation soft-fail), and the changes after it;
  lt     the same, with revocation required and every certificate, list and response taken from the file's DSS;
  ades   ETSI EN 319 102-1 long-term validation (AdES-LTA): the document time-stamps after the signature are its
         proof of existence, so a file without one cannot pass, however complete its data;
  future the AdES-LTA validation simulated ten years ahead, as if each document time-stamp were renewed in time.
"""

import asyncio
import json
import sys
from datetime import datetime, timedelta, timezone

from pyhanko.keys import load_cert_from_pemder
from pyhanko.pdf_utils.reader import PdfFileReader
from pyhanko.sign.validation import ades
from pyhanko.sign.validation.dss import DocumentSecurityStore
from pyhanko.sign.validation.errors import NoDSSFoundError
from pyhanko.sign.validation.pdf_embedded import async_validate_pdf_signature
from pyhanko.sign.validation.policy_decl import (
    PdfSignatureValidationSpec,
    RevinfoOnlineFetchingRule,
    RevocationInfoGatheringSpec,
    SignatureValidationSpec,
)
from pyhanko_certvalidator import ValidationContext
from pyhanko_certvalidator.context import CertValidationPolicySpec
from pyhanko_certvalidator.policy_decl import REQUIRE_REVINFO, CertRevTrustPolicy
from pyhanko_certvalidator.registry import SimpleTrustManager


def spec(root):
    policy = CertValidationPolicySpec(
        trust_manager=SimpleTrustManager.build(trust_roots=[root]),
        revinfo_policy=CertRevTrustPolicy(REQUIRE_REVINFO),
    )
    return PdfSignatureValidationSpec(
        SignatureValidationSpec(
            cert_validation_policy=policy,
            revinfo_gathering_policy=RevocationInfoGatheringSpec(
                online_fetching_rule=RevinfoOnlineFetchingRule.LOCAL_ONLY
            ),
        )
    )


def subindication(result):
    indication = result.ades_subindic
    return {
        'status': indication.status.name,
        'subindication': indication.name,
        'message': result.failure_msg,
    }


def from_dss(reader, root):
    settings = {'trust_roots': [root], 'allow_fetching': False, 'revocation_mode': 'hard-fail'}
    try:
        return DocumentSecurityStore.read_dss(reader).as_validation_context(settings)
    except NoDSSFoundError:
        return ValidationContext(crls=[], ocsps=[], **settings)


async def judge(signature, root, mode):
    if mode in ('basic', 'lt'):
        if mode == 'basic':
            context = ValidationContext(trust_roots=[root], allow_fetching=False, revocation_mode='soft-fail')
        else:
            context = from_dss(signature.reader, root)
        status = await async_validate_pdf_signature(
            signature, signer_validation_context=context, ts_validation_context=context
        )
        return {
            'intact': status.intact,
            'valid': status.valid,
            'trusted': status.trusted,
            'coverage': status.coverage.name if status.coverage else None,
            'modification': status.modification_level.name if status.modification_level else None,
            'bottom_line': status.bottom_line,
        }
    if mode == 'ades':
        result = await ades.ades_lta_validation(signature, spec(root))
        judged = subindication(result)
        judged['evidence_record'] = result.oldest_evidence_record_timestamp is not None
        return judged
    if mode == 'future':
        later = datetime.now(tz=timezone.utc) + timedelta(days=3650)
        return subindication(await ades.simulate_future_ades_lta_validation(signature, spec(root), later))
    raise ValueError('unknown mode ' + mode)


async def main(path, root_path, mode):
    root = load_cert_from_pemder(root_path)
    with open(path, 'rb') as stream:
        reader = PdfFileReader(stream)
        for signature in reader.embedded_regular_signatures:
            judged = await judge(signature, root, mode)
            judged['field'] = signature.field_name
            print(json.dumps(judged))


if __name__ == '__main__':
    asyncio.run(main(sys.argv[1], sys.argv[2], sys.argv[3]))
